# Discovery D15, part 3 — search

One search looks through activities, events, communities, places and opportunities, in English and Nepali. It finds only what a person could also reach by paging through the lists.

## Operations

| Operation | Route | Answer |
| --- | --- | --- |
| SearchDiscovery | `GET /api/v1/discovery/search?q=&area=` | 200 with up to 6 cards of each list |
| BrowseActivities, BrowseEvents, BrowseCommunities, BrowsePlaces, BrowseOpportunities | The list of the feature, with `q=` | 200 with one page of that list |

They need the scope `discovery:use`, an account that [may use Discovery](DISCOVERY_PROFILE.md#who-may-use-it), and share the limit of 120 requests a minute. A finished profile is not needed.

- **`q`** has 2 to 100 characters, at least two of them letters, and no control characters. Nepali vowel signs count as letters. Anything else gives 400 `invalid_input`.
- **`area`** is the code of one city or municipality. Communities and listings without an area are found in every area. Without `area`, all of Nepal is searched.
- **The answer** has the lists `activities`, `events`, `communities`, `places` and `opportunities`, with the same cards as the features. A list is null while its feature is switched off and empty when nothing fits.
- **"See all"** opens the list of the feature with the same `q` and `area`, and every other filter of that list still works beside it. That list leaves out what has no area once `area` is set, as it always does.

## What is searched

| List | Words come from |
| --- | --- |
| Activities | Title, description |
| Events | Title, description, venue |
| Communities | Name, description |
| Places | Name, address |
| Opportunities | Title, description |

Every record is also found by the English and Nepali names of its category, its municipality and its district. So "sports", "खेलकुद", "Pokhara" and "पोखरा" find the same activity, whatever language its title is in. A title itself is not translated: an English word does not find a Nepali title.

- **Every word has to fit**, in any order, and each one may be only the start of a word. "phot pokh" finds "Photo walk in Pokhara".
- **Spelling.** Capitals, accents and punctuation do not matter. Nepali letters that are often written for each other are equal: ि and ी, ु and ू, ँ and ं, व and ब, श, ष and स, and a nasal letter or a dot before a consonant, as in सङ्गीत and संगीत.
- **Order.** Each list keeps its own order: the soonest plans, the newest communities and listings, places by name. There is no score, so the pages of a list stay stable.

## What is never found

- **People.** Nobody can be looked up by name. [People](PEOPLE.md) suggests them by what they share.
- What the lists do not show: drafts, what waits for staff, what is over, invite-only activities and communities, plans for members only, hidden places, and everything of a person who was blocked, in both directions, or who is not active.
- **Text that not everybody may read.** A meeting place that only members see, the online link of an event, the rules of a community, posts and applications are not among the words, so a search cannot be used to guess them.

## Privacy

What a person searches for can say a lot about them. It is not stored, and it is not logged: the request log has the path without the part after `?`. The app should not send it to an analytics service either.

## How it is built

- Migration `043_search.sql` adds the column `search_words` to the five tables. A trigger fills it with every change of the text, the category or the area, whoever makes it: a person, staff, or the refresh of the places. A record that is deleted takes its words with it.
- `wecan.words_in` brings a text into one form, and both sides of a search use it. `wecan.search_query` turns what was typed into a query. The words hold no punctuation, so nothing a person types can act as an operator.
- The words stay in the table of their feature. There is no shared index, so each list applies its own access rules and its own role.
- Every list has a GIN index that covers only what it can show.
- `DiscoveryCardsReader` reads the first cards for both the [first screen](DISCOVERY_HOME.md) and the search.
- A migration that renames a category or an area has to refresh the words of its records, for example with `UPDATE wecan.activities SET area_code = area_code`.

## Local testing

The Postman folder "28. Search" searches in both languages. Switch the features on first, as described in [SHARED_PARTS.md](SHARED_PARTS.md).

## To be confirmed by the owner

- People cannot be searched by name.
- Up to 6 cards of each list, and no list of recent searches on the server.
