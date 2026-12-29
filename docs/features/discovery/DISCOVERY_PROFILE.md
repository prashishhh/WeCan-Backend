# Discovery D1 — the Discovery profile

Step D1 lets a person set up the profile that Discovery will show to others: what they look for, their interests, city or municipality, bio and languages. It also gives them the switch to appear or stay hidden. It is the first step of [Phase 1](DISCOVERY_DESIGN.md#7-build-order) and follows sections 3, 4 and 19 of the [requirements](DISCOVERY_REQUIREMENTS.md), [decision 0003](../../decisions/0003-token-issuance.md) (note 16) for the new scope, and the coding standard's least-privilege roles.

A profile needs a [photo](PHOTOS.md) approved by staff that shows the person's own face (C6, C7, C38). Until then the switch answers 409 `profile_incomplete` with `photo`. [People](PEOPLE.md) shows it to others.

## Operations

| Operation | Route | Answer |
| --- | --- | --- |
| GetDiscoveryProfile | `GET /api/v1/discovery/profile` | 200 with every answer, the person's own `age`, `visible`, `missing` and `consentDocument` |
| SaveDiscoveryProfile | `PUT /api/v1/discovery/profile` | 200 with the saved profile |
| ChangeDiscoveryVisibility | `PUT /api/v1/discovery/profile/visibility` `{"visible", "consentDocumentId"}` | 200 `{"visible"}` |
| ListInterests | `GET /api/v1/discovery/interests` | 200 `{"items": [{"code", "name", "nameNe"}]}` |
| ListLanguages | `GET /api/v1/discovery/languages` | The same form |
| SearchAreas | `GET /api/v1/discovery/areas?query=pokh` | 200 with at most 20 areas, each with its district and province |

All six need the scope `discovery:use` and answer 404 while the token server is off. The account is always the token's own. One account may send 120 requests a minute to these routes together, then gets 429 `rate_limited` with `Retry-After`.

## Who may use it

An active account with a recorded birth date and an age of 18 or over, by the UTC date. Everyone else gets 403 `discovery_not_available`, which does not say which of the three failed. This includes the choice lists, so no part of Discovery opens for them. Old accounts without a birth date are refused as well.

| Caller | Answer |
| --- | --- |
| No token, or an expired or signed-out one | 401 |
| A token without `discovery:use`, or from an outside provider | 403 `forbidden` |
| Suspended, no birth date, or under 18 | 403 `discovery_not_available` |
| Any other account | Only its own profile. No route takes an account identifier. |

## Rules for the answers

| Answer | Rule | Refused with 400 |
| --- | --- | --- |
| `intents` | Any of `friendship`, `socializing`, `activities`, `study`, `fitness`, `exploration`, `professional_networking`. Dating is not a value (C9). | `invalid_intents` |
| `interests` | Up to 10 codes from the list | `invalid_interests` |
| `areaCode` | One of the 753 cities and municipalities. A district or province is not accepted. | `invalid_area` |
| `bio` | 20 to 300 visible characters in any script. No invisible or direction-changing characters. | `invalid_bio` |
| `bio` | No phone number, email address or link (C33) | `contact_details_not_allowed` |
| `languages` | Up to 5 codes from the list | `invalid_languages` |
| `showAge` | True or false. Others would see a number of years, never the date. | `invalid_input` |

- **Unfinished answers are kept.** An empty list or null leaves a question open, so a person who stops half-way finds their answers again. A save replaces every answer, and a request that leaves a member out is refused, so nothing is erased by accident.
- **`missing`** names the required answers that are still open, in the order the app asks for them: `intents`, `interests`, `area`, `bio`, `photo`.
- **`age`** is the person's own age in whole years by the UTC date, never the birth date. It is there whatever `showAge` says, so the app can show what others would see (C53). Only the person reads it here; others see an age on a [card](PEOPLE.md) only while `showAge` is true.
- **A visible profile stays complete.** Emptying a required answer returns 409 `profile_incomplete`. The person hides first.
- **Contact details** are found in Nepali and full-width digits too, with spaces or dashes between them. The check stops ordinary mistakes. Someone who writes a number in words or names a social media account can still get past it, which reports and staff handle.
- **Banned words** (C23) in the bio return 400 `text_not_allowed`, see [SAFETY.md](SAFETY.md#banned-words).

## Appearing and hiding

A profile starts hidden. To appear, the person accepts the current `discovery` document, which explains what others will see, and the app sends its identifier. Every required answer must be filled in.

| Case | Answer |
| --- | --- |
| Something is missing | 409 `profile_incomplete`, with `missing` |
| A newer document was published | 409 `consent_outdated`. The app reads the profile again and shows the new one. |
| No document is published | 503 `consent_unavailable` |

Hiding needs nothing, works at once and keeps the answers. Each change is written to the consent history in the same transaction: an acceptance when appearing, a withdrawal when hiding. Repeating the current state records nothing.

When an account is deactivated or its deletion is requested, the same transaction hides the profile. It stays hidden after the account comes back, until the person turns it on again (C33). A completed deletion removes the profile and every chosen value. Consent history stays, attached to an identifier that leads to no person, as for the other documents.

## The lists

- **Interests** (40) and **languages** (22) are a starting list for the owner to review. A later migration can add a value or stop offering one. A value that is no longer offered stays valid for people who already chose it.
- **Areas** are all 753 local levels of Nepal, in 77 districts and 7 provinces, with English and Nepali names. The search ignores case, spaces and dashes, and treats common Nepali spelling variants as equal, such as काठमाडौं and काठमाडौँ. Typing a district lists its cities and municipalities. Twenty-two names are used more than once, so the app shows the district.
- **Skills and categories** from the [design](DISCOVERY_DESIGN.md#5-proposed-tables) are not here yet. Nothing in a profile uses them, so each comes with the first feature that does.

### Where the area data comes from

| Data | Source | Licence |
| --- | --- | --- |
| Names, kinds and hierarchy | Survey Department of Nepal and OCHA, "Nepal - Subnational Administrative Boundaries" (COD-AB, 2024), and Nepali Canonical Local Levels, both through the npm package `nepal_geo` 1.2.1 | CC BY 3.0 IGO, CC BY 4.0 |
| Nepali names of districts and provinces | National Statistics Office of Nepal, through the npm package `@codedeb/nepal-geo` 0.1.0 | Apache-2.0 for the package |
| Centres | Calculated from the boundaries of LocalBoundaries by Open Knowledge Nepal, through the npm package `nepal-administrative-map` | CC BY 4.0 |

The two boundary sets were made independently. The recorded land area of 748 of the 753 local levels agrees between them within 5%, which confirms that names and centres belong together. The other five are places where the first set mixes in a national park, or a border that was redrawn, and their centres come from the second set as for all others. Five English spellings that did not match their Nepali names were corrected: Kamala, Nason, Neshyang, Sharada and Surnaya.

Only plain data was taken. No package is a dependency of this backend, and none of their code runs here. **The app must credit the sources** on its "About" or licences screen, for example: "Area data: Survey Department of Nepal and OCHA (CC BY 3.0 IGO), Nepali Canonical Local Levels and Open Knowledge Nepal (CC BY 4.0), modified."

A centre describes an area, not a person. It serves the [rounded distances](PEOPLE.md#distance) of People (C30). The API never returns it, and the profile role cannot read it.

## Concurrency

Each change share-locks the account row, then locks the profile row. Deactivation and a deletion request lock the account row for themselves, so a profile can never become visible after its account stopped being active (tested with both at once). Two saves of one profile take turns, so the last one wins as a whole and answers are never mixed (tested).

## Data

Migration `020_discovery_profile.sql` adds `areas`, `interests`, `languages`, `discovery_profiles`, `user_intents`, `user_interests` and `user_languages`, a view of the areas without their centres, and three functions. Migration `021_discovery_choices.sql` fills the lists. Both only add; an older API version keeps working beside them. The lists use a readable code as their key instead of a UUID, because the rows are fixed by migration and the app sends the code.

| Data | Purpose | Seen by | Kept until |
| --- | --- | --- | --- |
| Intents, interests, area, bio, languages, show-age choice | The profile the person chooses to show | Only its holder in this step | Changed by the holder, or the account's deletion completes |
| Time it became visible, accepted document | Proof of the choice to appear | Nobody through the API | Hidden, or as above |

The birth date stays in `user_profiles`. No copy, no calculated age and no position is stored. The function `discovery_age` calculates the person's own age when the profile is read (migration `059_own_age.sql`). No answer or search text is written to a log (tested). This step also takes the query string out of the request log for the whole API, which keeps sign-in state and provider codes out of it too: each request is one line with its method, path, status and duration.

## Database role

The new role `wecan_discovery_profile` in [tools/sql/discovery-profile-role.sql](../../../tools/sql/discovery-profile-role.sql), connected through ConnectionStrings__WeCanDiscoveryProfile, which the API requires while the token server is on. It reads and saves profile answers, reads the lists and adds consent records. It learns whether an account may use Discovery only as a yes or no, and its age only in whole years. It cannot read accounts, birth dates, contacts, names or consent history, change a list, or delete a profile. The account deletion role gains only what hiding and removing need, and cannot read an answer. [registration_checks.sql](../../../tests/WeCan.Api.IntegrationTests/registration_checks.sql) asserts both.

## App review

Apple's [App Review Guidelines](https://developer.apple.com/app-store/review/guidelines/) shape the order of the work:

| Guideline | Here |
| --- | --- |
| 1.2 User-generated content: filtering, reporting, blocking and a published contact | No profile can be shown before these exist: [blocking, reporting and the word filter](SAFETY.md) (D2) and the [staff check of photos](PHOTOS.md#the-check-by-staff) (D6) |
| 5.1.1 Collect only what is needed, with consent that can be withdrawn | Languages and showing the age are optional. Appearing is a separate choice, and hiding withdraws it at once. |
| 5.1.1(v) Account deletion in the app | The deletion removes this data as well |
| 5.1.2 and 5.1.5 Location only where it is needed | The person picks an area by name. The backend never asks for GPS or stores a position. |

## Local testing

After pulling, run `bash tools/local-db.sh reset`: it applies migrations 020 and 021, creates the role, publishes a placeholder `discovery` document and adds ConnectionStrings__WeCanDiscoveryProfile to `.env` without changing other values. The Postman collection's folder "11. Discovery profile" signs in with `discovery:use`, reads the lists, searches an area, saves unfinished and finished answers, and shows why the profile cannot appear yet.

## Before launch

- The `discovery` document must be written, reviewed and published. Without it nobody can appear.
- The owner reviews the interests, the languages and their Nepali names.
- The app shows the data credit above.
