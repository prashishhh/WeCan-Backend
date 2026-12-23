# Phone 3C — sign in with a phone number

Step 3C lets an account that signed up by phone ([3B](../registration/PHONE_REGISTRATION.md)) sign in with its number and password. It uses the same sign-in page, devices, tokens and limits as email sign-in ([SIGN_IN.md](SIGN_IN.md)). Signing in never sends a WhatsApp code, so it costs nothing.

## The sign-in page

- The field is now **Email or phone number**. The form field is named `login` instead of `email`, a plain text field, because a browser refuses a phone number in an email field.
- Text with an `@` is read as an email address. Anything else must be an international mobile number with `+` and the country code. Spaces, dashes, dots and brackets are fine.
- `login_hint` may carry an email address or a phone number. A phone hint is shown in its E.164 form, such as `+9779841234567`.

The page and its form belong to the API, and no app reads or posts the form fields itself, so renaming the field breaks no client. The OpenAPI contract shows the new name.

## Rules

| Rule | Email | Phone |
| --- | --- | --- |
| Who can sign in | Verified email, a password, status Active | Verified number, a password, status Active |
| Limit per name | 10 attempts in 15 minutes (`login-email`) | 10 attempts in 15 minutes (`login-phone`), shared by every spelling |
| Network limit | 20 attempts per client address in 15 minutes, for both | |
| Unknown name, no password, wrong password | The same page and about the same time | Same |
| Unusable input, such as a number without `+` or a landline | Treated like a wrong password, and counted only against the network | Same |

## What is not sent

The new-device email needs an email address, so a phone-only account gets no new-device notice yet. Its devices are still listed and can be signed out under `/api/v1/sessions`. A WhatsApp notice would need its own approved template and a decision on its cost.

## Grants and rollout

[signin-role.sql](../../../tools/sql/signin-role.sql) now lets `wecan_signin` read `users.phone_number` and `users.phone_number_confirmed`. Run this in each existing database before switching binaries:

```sql
GRANT SELECT (phone_number, phone_number_confirmed) ON wecan.users TO wecan_signin;
```

No migration is needed. Rollback: deploy the previous binary. Its page posts `email` again, and phone accounts cannot sign in until 3C returns.

## Tests

- Application: a phone number signs in under its own limit with one lookup key for every spelling; the phone limit stops even the right password; unusable names check nothing; the page fills in a phone hint.
- Integration: a phone account signs in through the page and redeems the code, and its token works on `/api/v1/users/me`; a wrong password and an unknown number give identical pages; unusable numbers get the same page; ten attempts in mixed spellings lock the number; the number and password never reach logs at Trace; the role's grants are checked in `registration_checks.sql`.
