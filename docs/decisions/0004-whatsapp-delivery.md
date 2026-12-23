# 0004 — Send phone verification codes through the WhatsApp Cloud API

Accepted by the owner on 2026-12-23 · Owner — backend maintainers

## Context

The [registration requirements](../features/registration/REGISTRATION_REQUIREMENTS.md) make WhatsApp the only delivery channel for phone verification. There is no SMS fallback. Each code is a paid message, and the [registration design](../features/registration/REGISTRATION_DESIGN.md) requires a daily spending cap with alerts at 50%, 80% and 100% that stops paid sends at the cap. Numbers must be normalized to E.164 so one number cannot be registered or counted twice. The [coding standard](../CODING_STANDARD.md#1-team-conventions-and-decision-ownership) requires a decision record for a new dependency and a new provider.

The owner asked on 2026-12-23 whether a free option exists. None does for real WhatsApp delivery. Meta charges per delivered authentication message. On 2026-12-23 a third-party copy of Meta's rate card listed about USD 0.0034 for a Nepal number when the business's primary location is Nepal, and about USD 0.11 under the authentication-international rate. Confirm these figures against [Meta's pricing page](https://developers.facebook.com/documentation/business-messaging/whatsapp/pricing) before launch. Meta's free test number covers development.

## Decision

1. **Provider.** Call Meta's [WhatsApp Cloud API](https://developers.facebook.com/documentation/business-messaging/whatsapp/templates/authentication-templates/copy-code-button-authentication-templates/) directly over HTTPS. There is no SDK. Send an approved authentication template with a copy-code button. Pin the Graph API version in configuration, defaulting to v26.0.
2. **Numbers.** Use [libphonenumber-csharp](https://github.com/twcclegg/libphonenumber-csharp) 9.0.46 (Apache-2.0), a port of Google's numbering plan data, in Infrastructure only. Accept only international input with a plus sign. Accept only numbers that can be mobile, and reduce every number to E.164. Domain holds the canonical `PhoneDestination` and checks only its shape. Domain and Application keep no package references.
3. **Budget.** Count every WhatsApp message in the shared database counter from [SHARED_LIMITS.md](../features/registration/SHARED_LIMITS.md), in one window per day for the whole service. Count before sending, so concurrent requests and failed sends can never exceed the cap. The owner's cap, `WhatsApp:DailyMessageLimit`, is required whenever WhatsApp is configured. Alerts are log entries at fixed event ids, which the hosting provider's log alerts turn into notifications.

## Alternatives

| Option | Why not now |
| --- | --- |
| A business solution provider such as Twilio or 360dialog | Adds a margin on every message and a second vendor holding phone numbers. It can be swapped in behind `IPhoneCodeSender` later if Meta onboarding becomes a problem. |
| SMS gateway | Ruled out by the requirements. |
| Hand-written number rules | Numbering plans change often. A maintained data set is safer than a regular expression. |
| Firebase phone authentication | Moves verification to another identity provider and uses SMS, against decisions 0003 and the requirements. |

## Tradeoffs

- Direct integration means WeCan handles Meta's onboarding, template approval and access token rotation itself.
- The budget counts attempts, not delivered messages, so a provider outage uses budget without cost. This errs on the safe side.
- libphonenumber's data updates arrive as package updates. Dependency review keeps it current.

## Rollout

Step 3A only adds the sender, the parser and the budget. Nothing calls them until phone sign-up (3B). Without `WhatsApp:AccessToken`, delivery reports unavailable and nothing is counted. Before enabling in any shared environment, follow the Meta setup in [WHATSAPP.md](../features/registration/WHATSAPP.md#meta-setup), set the daily cap and route the alert event ids to the owner.

## Rollback

Remove `WhatsApp:AccessToken`. Phone delivery then reports unavailable and the app offers email, Google or Apple. No schema changes are involved.
