# Discovery D15, part 1 — alerts on the phone

An important notification also reaches the phone while the app is closed (decision C24). A person chooses which groups they want, and [when the phone stays silent](#quiet-hours). Everything stays in the [list inside the app](CONNECTIONS.md#notifications), whatever they choose. Why Firebase is used is in [decision 0009](../../decisions/0009-phone-alerts.md).

## Operations

| Operation | Route | Answer |
| --- | --- | --- |
| GetNotificationSettings | `GET /api/v1/notifications/settings` | 200 with the six switches |
| SaveNotificationSettings | `PUT /api/v1/notifications/settings` with all six | 204 |
| GetQuietHours | `GET /api/v1/notifications/quiet-hours` | 200 `{"isOn", "from", "until", "timeZone"}` |
| SaveQuietHours | `PUT /api/v1/notifications/quiet-hours` with all four | 204 |
| RegisterPhone | `PUT /api/v1/notifications/devices/{installationId}` `{"registrationId", "language"}` | 204 |
| RemovePhone | `DELETE /api/v1/notifications/devices/{installationId}` | 204, whether or not it was there |

All need the scope `discovery:use` and share the limit of 120 requests a minute. All but the last need an account that [may use Discovery](DISCOVERY_PROFILE.md#who-may-use-it). Removing a phone always works.

## What reaches the phone

| Switch | Kinds |
| --- | --- |
| `messages` | `message_received` |
| `requests` | `connection_requested`, `activity_requested`, `community_requested`, `application_received` |
| `invitations` | `now_invitation_received`, `activity_invited`, `community_invited` |
| `answers` | `connection_accepted`, `connection_matched`, `now_invitation_accepted`, `activity_accepted`, `activity_declined`, `community_accepted`, `application_accepted`, `application_declined` |
| `changes` | `activity_changed`, `activity_cancelled`, `event_changed`, `event_cancelled`, `event_registration_removed`, `now_plan_cancelled` |
| `reminders` | `activity_reminder`, `event_reminder` |

Every switch is on until the person changes it, but nothing arrives before they allow alerts when the phone asks. All other kinds, such as decisions of staff or updates of an organizer, stay in the app.

**What an alert says.** A title and one sentence that are the same for everybody, in English or Nepali as the app registered the phone. For example "New message. Someone wrote to you." It never holds a name, a title of a plan or a word that a person wrote. The texts are in `AlertTexts`.

**One silent chat.** A person can [mute one chat](CHAT.md#muting-a-chat) and keep the alerts of all others (decision C55).

**One alert, not many.** A chat has one unread notification until it is read, so it gives one alert, however many messages arrive. An alert of the same kind about the same record replaces the one before.

## Quiet hours

Each person can choose hours in which their phones stay silent (decision C45). They are off until the person switches them on, and the app suggests 22:00 to 07:00.

- **Every phone of the account is silent.** The notification is in the app at once, as always.
- **One alert at the end.** When something is still unread, each phone gets a single "New notifications. Something new is waiting for you in WeCan." Its `type` is `notifications_waiting`, without `subjectId` and `notificationId`, and the app opens the list. Nothing follows one by one. What was read, switched off, muted, taken back or came from somebody blocked meanwhile does not count.
- **What comes through,** because it would be useless afterwards:

| Comes through | When |
| --- | --- |
| `activity_changed`, `activity_cancelled`, `event_changed`, `event_cancelled`, `event_registration_removed` | The plan starts within 12 hours |
| `activity_reminder`, `event_reminder` | The plan starts within 12 hours |
| `now_invitation_accepted`, `now_plan_cancelled` | Always |

- An alert that comes through says as little as every other one. A group that is switched off stays off.
- **Time zone.** `from` and `until` follow the clock on the wall in `timeZone`, also over midnight and on nights when the clock is changed. The app sends the zone of the phone, and sends it again when the person travels. It counts for all phones of the account.
- **A change counts at once,** also for what is being held back.
- A summary that Google does not take is tried for about an hour. It is not a promise: phones have their own quiet modes too.

## What the app does

1. Make a random UUID at the first start and keep it. This is `installationId`.
2. Ask for the permission at a moment where it makes sense, such as after the first request, and not at the first start. Apple does not allow [requiring it](https://developer.apple.com/app-store/review/guidelines/) for using the app (4.5.4).
3. Once allowed, register with Firebase (`firebase_messaging` 17 or later, with installation IDs switched on in both native projects) and send the installation ID that Firebase gives as `registrationId`. Do this at every start, after every sign-in, and when Firebase or the person changes the value or the language.
4. Remove the phone before signing out, and when the person takes back the permission.
5. On Android, create one notification channel for each switch, with the names in the table above.
6. When an alert is tapped, read `type`, `subjectId` and `notificationId` from its data, mark the notification as read, and open the record. The app asks the API for it as always, so an alert never opens something the person may no longer see.
7. While the app is open, show nothing for an alert. The [live connection](CHAT.md#the-live-connection) already told it.

## Whose phone it is

- A phone belongs to the account that registered it last. When another person signs in on it and registers, it leaves the first account at once, also when both do so at the same moment (tested).
- It is tied to the sign-in that registered it. When that ends, by signing out, from another device, by a new password or after 30 days without use, nothing more is sent, even if the app could not say goodbye.
- An account has at most 10 phones, so that repeated installations do not pile up. The one not heard of for longest goes first.
- A phone that did not register for 60 days is forgotten. Google itself takes one for lost after a month.
- When Google answers that the app is no longer on a phone, the phone is forgotten.

## How an alert is sent

1. The transaction that adds a [notification](CONNECTIONS.md#how-an-event-becomes-a-notification) also adds one row for each phone of the recipient, when the kind reaches phones and a push service is configured.
2. Every two seconds `PhoneAlertService` takes up to 50 rows. Several servers can do so at once, and each row goes to one of them (tested).
3. An alert is dropped unsent when the notification was read, when the person switched the group off or muted the chat, when the phone is signed out, when the account may not use Discovery, or when the other person is blocked, suspended or gone. When a notification is taken back or removed, its rows disappear with it.
4. Google gets one request with a limit of 10 seconds.

| Google answers | What happens |
| --- | --- |
| It took the alert | The row goes |
| 404 with `UNREGISTERED` | The phone goes, with everything that waits for it |
| 400 | The row goes. The log shows the status. |
| 401, 403, another 404, 429, 5xx, or nothing | Another attempt after 1, 2, 4, 8 and 16 minutes, or later if Google asks for that. After an hour it is dropped. |

Google keeps an alert for a phone that is switched off for a day, and for an hour when it is about WE CAN NOW or a reminder.

## Data

Migration `042_phone_alerts.sql` adds the tables below and the function `is_signed_in`. Migration `051_quiet_hours.sql` adds the quiet hours to the settings, a mark for alerts that are held back, and the function `plan_start`. Both only add.

| Data | Purpose | Seen by | Kept until |
| --- | --- | --- | --- |
| Settings: six switches, quiet hours and their time zone | Sending what the person wants, when they want it | That person | The account is deleted |
| Phone: installation, Firebase ID, sign-in, language, last registration | Reaching the phone | Nobody | It is removed, unknown to Google, or 60 days old. At the latest the account is deleted. |
| Waiting alert: notification, phone, attempts | Sending it once | Nobody | It was sent, or an hour. One that is held back: until the quiet hours end, and an hour more |

The role `wecan_notifications` got the new tables. It asks whether a sign-in still counts through `is_signed_in`, and reads no session. For quiet hours it asks `plan_start` when a plan starts, and reads no plan. Whether a person muted a chat it asks `has_muted_chat`, and reads no chat. The grants are in [notifications-role.sql](../../../tools/sql/notifications-role.sql), and [registration_checks.sql](../../../tests/WeCan.Api.IntegrationTests/registration_checks.sql) asserts them.

Google and Apple process the Firebase ID, the kind, the two identifiers and the time. The privacy policy has to name them. Logs hold the HTTP status only.

## Setting up Firebase

Needed before launch, once, by an owner of the Google Cloud project:

1. In the [Firebase console](https://console.firebase.google.com/), add Firebase to the existing Google Cloud project and register the iOS and the Android app. Switch Google Analytics off, because WeCan does not need it.
2. For iPhones, make an APNs key in the Apple Developer account and upload it under Project settings, Cloud Messaging. This needs the paid Apple membership.
3. In Google Cloud, make a custom role with the single permission `cloudmessaging.messages.create`, and a service account that has only this role.
4. Make a JSON key for this service account, store it outside Git where only the API can read it, and set `Push__CredentialsPath` to its path. Replace the key if it was ever shown to anybody.

A file that is missing or is no service account key stops the API at startup, with a message that repeats nothing from it.

## To be confirmed by the owner

- The sentences in English and Nepali.
- A lost seat at an event counts as a change and reaches the phone. Updates by an organizer and replies in a community do not.
- The sentence after quiet hours, in English and Nepali.

## App review

- The app works without the permission, and each group can be switched off in the app (Apple guideline 4.5.4).
- No alert advertises anything.
- The privacy answers in App Store Connect and Google Play have to list the device identifier, used for app functionality and linked to the account.

## Local testing

After pulling, run `bash tools/local-db.sh reset`. It applies the migrations. The Postman folder "26. Phone alerts" saves settings and quiet hours and registers a phone with an invented ID. Without a key file nothing is sent. The tests replace Google, and none of them reaches it.
