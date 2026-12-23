# Phone 3A — WhatsApp delivery, phone numbers and the daily budget

Step 3A adds the building blocks for phone sign-up: one canonical form for phone numbers, a WhatsApp sender and a daily cap on paid messages. No route changes yet. Phone sign-up (3B) is the first caller, so `POST /start` with a phone number still answers 503 `delivery_unavailable`. The reasons for the choices are in [decision 0004](../../decisions/0004-whatsapp-delivery.md).

## Phone numbers

`IPhoneNumberParser` turns what a person typed into a `PhoneDestination` in E.164 form, such as `+9779841234567`.

| Input | Result |
| --- | --- |
| `+977 984-123-4567`, `+977 (984) 123.4567`, `+9779841234567` | All become `+9779841234567` |
| No plus sign, such as `9841234567` or `00977…` | Refused. The country is never guessed. |
| A landline, such as `+977 1 4123456` | Refused, because WhatsApp needs a mobile number |
| Extensions, letters, other digit scripts, tabs, more than 32 characters | Refused before parsing |

A refusal never says why. The masked form shown to the person keeps the country code and the last two digits, `+977 ******67`, with a fixed number of stars so the length is not revealed.

## WhatsApp sender

`MetaWhatsAppCodeSender` posts an authentication template to `https://graph.facebook.com/{version}/{phone-number-id}/messages`. The code appears twice in the request, for the message body and for the copy-code button. Meta fixes the wording, adds "For your security, do not share this code." and shows the expiry set on the template.

- One attempt with a 10-second deadline and no retries, so a slow provider cannot cause a second paid message.
- Logs keep only the HTTP status. The number, the code, the token and Meta's response body, which can repeat the number, never reach a log.
- Only six-digit codes are accepted, which the tests check.

## Daily budget

Every send goes through `PhoneCodeDelivery`:

1. If WhatsApp is not configured, it returns false without counting.
2. It counts the message in the shared database counter `whatsapp-daily-budget`. The window is one day and starts with its first message.
3. The messages that reach 50% and 80% of the cap log a warning with event id 4101. The message that reaches 100% logs an error with event id 4102. Each fires once per window, even under concurrent requests.
4. Past the cap it returns false. The person is offered another sign-up method, as with any delivery failure.
5. Otherwise it sends.

A message is counted before it is sent, so failed sends use budget too. This errs on the side of never overspending.

## Settings

Set these in `.env` for local use. In production they come from the hosting provider's secret store.

| Setting | Required | Meaning |
| --- | --- | --- |
| `WhatsApp__AccessToken` | To enable | System user access token. Without it nothing is sent. |
| `WhatsApp__PhoneNumberId` | With a token | The numeric id of the sending number, from WhatsApp Manager |
| `WhatsApp__TemplateName` | With a token | The approved authentication template, such as `wecan_verification_code` |
| `WhatsApp__TemplateLanguage` | No | The template's language, `en_US` by default |
| `WhatsApp__ApiVersion` | No | The Graph API version, `v26.0` by default |
| `WhatsApp__DailyMessageLimit` | With a token | The owner's cap, from 1 to 1,000,000 messages per day |

The API refuses to start when a token is set and any other value is missing or malformed. The error names the setting, never its value.

## Meta setup

These steps are needed only to send real messages. Building and testing need none of them.

1. Create a Meta Business portfolio with Nepal as the primary business location, so Nepal numbers are charged the standard rate.
2. In the Meta developer dashboard, create an app with the WhatsApp product. Development can use Meta's free test number, which can message up to five registered recipient numbers.
3. Create an authentication template with a copy-code button, the security recommendation turned on and a code expiry of 5 minutes, matching the code lifetime.
4. Create a system user with the `whatsapp_business_messaging` permission and generate its access token.
5. Put the values in `.env`, choose a daily cap and restart the API.

## Tests

- Domain: E.164 shape, masking, and the alert thresholds for caps from 1 to 1,000.
- Application: sends within the budget, stops at the cap with alerts at 50%, 80% and 100%, does nothing when disabled, and counts failed sends.
- Integration: the exact Meta request, failure statuses, timeout, cancellation and redacted logs. Parser cases for Nepal, India, the UK and the US, plus refused input. Startup validation of every setting. Twenty concurrent sends against a cap of five on the real database send exactly five and alert once at each threshold. Two servers share one budget.
