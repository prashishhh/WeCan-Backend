# 0009 — Send phone alerts through Firebase Cloud Messaging

Alerts for important things were chosen by the owner on 2026-12-24 (decision C24). How they are sent is proposed with step D15 and accepted when its pull request is merged · Owner — backend maintainers

## Context

A phone shows an alert of a closed app only when it comes through Apple's or Google's own push service. The app is written in Flutter for both. An alert appears on a locked phone, so whatever it says can be read by others.

## Decision

1. **Firebase Cloud Messaging (FCM) for iPhones and Android phones**, through its [HTTP v1 interface](https://firebase.google.com/docs/reference/fcm/rest/v1/projects.messages). Google hands alerts for iPhones to Apple. It costs nothing.
2. **Installation IDs, not registration tokens.** Google [deprecated the tokens](https://firebase.google.com/docs/cloud-messaging/migrate/tokens-to-fids) in favour of Firebase installation IDs. The app is not written yet, so it starts with the new ones and never has to move. It needs `firebase_messaging` 17 or later.
3. **No text of a person leaves WeCan.** Google and Apple get the kind of event, the identifiers of the record and the notification, and one fixed sentence without a name.
4. **A queue in PostgreSQL**, filled in the transaction that adds the notification. A background service sends from it. Settings, blocks, reading and sign-ins are looked at when an alert is sent, not when it was made.
5. **No library.** Sending is one HTTPS request, and the access token is a signed statement ([RFC 7523](https://www.rfc-editor.org/rfc/rfc7523)) made with the JWT library that sign-in already uses.
6. **A service account of its own**, which may only send messages. Its key file is named by `Push:CredentialsPath` and never enters Git.

## Alternatives

| Option | Why not |
| --- | --- |
| Apple's service directly, and FCM for Android only | Two services, two keys and two sets of errors for the same sentence |
| A paid service such as OneSignal | Another company that learns who gets which alert, and a price that grows with the users |
| The `FirebaseAdmin` package | It brings several further packages for one request, and its own copy of the credentials logic |
| The text of a message in the alert | It would pass through Google and Apple and show on locked screens. C24 and the requirements exclude it. |
| Redis or another queue | PostgreSQL already keeps the notifications, and one transaction covers both |

## Tradeoffs

- **Google learns that a phone gets an alert of some kind**, and when. The privacy policy and the privacy answers in both stores have to say so.
- **An alert can come twice**, when a server stops between sending and saving. It replaces the first one on the phone.
- **An alert can be lost.** Neither service promises delivery. The list in the app is always complete.
- **Google refuses key files in some organizations.** Then the owner of the Google Cloud organization has to allow one for this service account, or the server needs another way to sign in.
- **It was not tried with a real phone**, because there is no app yet. The request and the answers follow Google's published description of the interface, revision 2026-12-11.

## Rollout

Migration 042 only adds. Without `Push:CredentialsPath` the API runs, phones can register, and nothing is prepared or sent. The setup is in [PHONE_ALERTS.md](../features/discovery/PHONE_ALERTS.md#setting-up-firebase).

## Rollback

Empty `Push:CredentialsPath` and restart. Notifications stay in the app. An earlier API version ignores the new tables.
