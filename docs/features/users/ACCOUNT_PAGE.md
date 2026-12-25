# Account 5E — the account page: deletion without the app, and appeals

A person who is suspended or banned cannot use the app. The account page on the web tells them why and until when, takes their appeal, and lets them delete the account. Everybody else can delete their account there without the app, as Google Play requires. It follows decision C42 of the [Discovery requirements](../discovery/DISCOVERY_REQUIREMENTS.md) and closes findings R8 and R9 of the [Module 2 review](../discovery/MODULE_2_REVIEW.md).

The page is `https://<sign-in domain>/account`. Link it in the app, in the Google Play listing and in the privacy policy.

## Operations

The page is HTML for a browser, in the look of the sign-in page. The forms are posted by the page itself, so the app never calls these routes.

| Operation | Route | Answer |
| --- | --- | --- |
| OpenAccountPage | `GET /account` | The first page, or the account after a return from Google or Apple |
| ProveAccount | `POST /account` with `login` and `password`, or `provider` | The account |
| SendAccountCode | `POST /account/code` with `login` | The field for the code |
| VerifyAccountCode | `POST /account/code/check` with `request` and `code` | The account |
| DeleteAccountOnPage | `POST /account/deletion` with `visit` and `confirm=yes` | The date of the deletion |
| KeepAccountOnPage | `POST /account/deletion/cancellation` with `visit` | The account is kept |
| SendAppeal | `POST /account/appeal` with `visit` and `text` | The account, with the appeal waiting |

Staff answer appeals through the [staff API](../discovery/REPORT_REVIEW.md), with a live staff session:

| Operation | Route | Who | Answer |
| --- | --- | --- | --- |
| GetAppeal | `GET /api/v1/staff/appeals/{appealId}` | Staff | 200 the person, the restriction, the text and who decided first |
| DecideAppeal | `POST /api/v1/staff/appeals/{appealId}/decision` `{"accept", "reason"}` | Staff; a manager with a recent code for a ban | 204 |

All routes answer 404 while the token server is off.

## Proving who you are

| Way | For whom |
| --- | --- |
| Password | Anybody with a password. Attempts count toward the [limits of the sign-in page](../login/SIGN_IN.md), so the page gives nobody more guesses. |
| Google or Apple | An identity that is linked to an account. One without an account starts no sign-up here. |
| A code by email or WhatsApp | A person who forgot the password. It is the code of a [password reset](../login/PASSWORD_RESET.md), with the same limits. It opens the page and cannot set a password afterwards. |

- Nothing here signs anybody in. No session, token or sign-in cookie is made, so a restricted person gets no part of the app back (tested).
- A wrong password and an unknown address look the same. The page for the code is the same whether or not an account exists.
- The page then holds a single-use proof for the next step. It works for 15 minutes, only its hash is stored, and a new password ends it.
- Every form has the anti-forgery field, so no other site can act for the person.
- The sign-in page of the app shows the same page, with 403, when a restricted person signs in correctly.

## What a restricted person learns

The page shows whether the account is suspended or banned, the rule that was broken, until when a suspension lasts, and where the appeal stands. It never shows the reason written for the team, who decided, who reported, or what was reported.

An account with a phone number only gets no email. The page is how that person learns all of this.

## Appeals

- One appeal for each suspension or ban, up to 1,000 characters. A new suspension can be appealed again.
- It joins the [waiting list](../discovery/REPORT_REVIEW.md#the-waiting-list) as `appeal`, to be answered within 24 hours. That is a target of the team. The page promises no time (C43).
- Somebody other than the person who restricted the account decides: 409 `other_person_needed`. When nobody else on the team may decide, the same person may, because otherwise nobody would ever answer. Having two managers avoids this for bans.
- Who may handle whom is as for [every decision](../discovery/REPORT_REVIEW.md#who-may-decide-about-whom).
- Accepting ends the restriction. Refusing leaves it as it is. Both are recorded with the reason, and an account with an email address is told. The page shows the answer to everybody.
- Lifting a restriction answers a waiting appeal too, which then leaves the list.

## Deletion

It is the deletion of [step 5A](ACCOUNT_DELETION.md): every device is signed out, Apple's access is revoked, an email is sent, and the personal data goes after 30 days. The differences:

- Suspended, banned and deactivated people can ask for it too.
- The page explains what is deleted and asks for a tick.
- A restriction stays with the account. Keeping the account later leads back to the suspension or ban, so the detour avoids nothing (tested). Accepting an appeal in the meantime ends the restriction and leaves the deletion as it is (tested).
- What stays after a deletion, and why, is in the [table of the review page](../discovery/REPORT_REVIEW.md#data).

## Data

Migration `048_account_page.sql` only adds:

| Data | Purpose | Seen by | Kept until |
| --- | --- | --- | --- |
| `account_page_visits`: hash of the proof, times | The next step on the page | Nobody | An hour after it expired, removed by the cleanup job, or with the account |
| `appeals`: text, times, answer | Deciding about the appeal | Staff | The text 12 months after the answer; the rest with the account |

The page works on the role `wecan_account_deletion`. That role cannot read restrictions or appeals. Two database functions answer for one account at a time: `restriction_in_force` and `send_appeal`. The role `wecan_moderation` reads and answers appeals. [registration_checks.sql](../../../tests/WeCan.Api.IntegrationTests/registration_checks.sql) asserts this.

Apply the migration together with the scripts for `wecan_account_deletion`, `wecan_moderation` and `wecan_cleanup` in `tools/sql`.

## A change to password resets

A suspended or banned person now gets a code when they ask for one, because the code is how they prove who they are. They can set a new password with it, and still cannot sign in to the app.

## Local testing

After pulling, run `bash tools/local-db.sh reset`, start the API with the token server on, and open `/account` in a browser. In Postman, folder "17. Report review" reads and answers an appeal.

## Before launch

- The address of the page in the Google Play form for account deletion, in the app and in the privacy policy.
- The texts of the page in Nepali, and a lawyer's look at both languages.
- A support address, for people who can no longer reach their email address, phone, Google and Apple account.
