# 0008 — Take places from a weekly extract of OpenStreetMap and keep corrections apart

OpenStreetMap was chosen by the owner on 2026-12-24 (decision C19). The way the data is downloaded, read and kept is proposed with step D13 and accepted when its pull request is merged · Owner — backend maintainers

**Open before launch: a lawyer reads the licence for this use.** This page describes what was read on 2026-12-24 and is no legal advice.

## Context

Places is the only content on launch day (C31), for all of Nepal (C29). The data of OpenStreetMap is free under the [Open Database Licence](https://osmfoundation.org/wiki/Licence_and_Legal_FAQ) (ODbL). It asks for two things that shape the design:

- **Credit.** "© OpenStreetMap contributors", linked to its copyright page, wherever the data is shown.
- **Share alike.** Who publishes a changed version of the database has to offer that version under the same licence.

The team also corrects entries and adds places of its own. OpenStreetMap's [guideline on combining databases](https://osmfoundation.org/wiki/Community_Guidelines/Collective_Database_Guideline_Guideline) does not free corrections of single entries from the second rule.

## Decision

1. **One download a week of the extract for Nepal** in the PBF format, from the address in `Places:SourceUrl`. [Geofabrik](https://download.geofabrik.de/technical.html) makes one every day. The API reads it in a background service, and the app only reads WeCan's own tables.
2. **Three parts in the database**: what the source says (`place_source_entries`), what the team changed (`place_corrections`) and what people see (`places`). A refresh never touches a correction, and the part that comes from OpenStreetMap can be handed out by itself.
3. **Corrections of OpenStreetMap entries are treated as falling under share alike.** WeCan can hand out these entries with their corrections on request, with the query in [PLACES.md](../features/discovery/PLACES.md#handing-out-the-data). Places that the team adds are stored without a link to an OpenStreetMap entry. They are not part of that data unless the lawyer says otherwise.
4. **The credit is part of the answer of the API**, so the app cannot forget it and its text can change without a new app version.
5. **The team never copies** from Google Maps or another map or website, because their terms do not allow it. It enters what it knows or checked itself.
6. **A small reader of its own for the PBF format**, about 400 lines. It reads only what places need and refuses everything unexpected. Its results were compared with those of `pyosmium`, the reader that OpenStreetMap's own tools use: the same 7,213 places from a generated file of 300,000 points.
7. **The area comes from outlines in PostgreSQL**, from the same open data as the [area list](../features/discovery/DISCOVERY_PROFILE.md#where-the-area-data-comes-from) (LocalBoundaries by Open Knowledge Nepal, CC BY 4.0). It needs no PostGIS.

## Alternatives

| Option | Why not |
| --- | --- |
| The public Overpass servers | Their [documentation](https://dev.overpass-api.de/overpass-doc/en/preface/commons.html) says that an app should not rely on them as its backend. |
| An Overpass server of WeCan's own | A further server to run for one question a week. |
| Google Places | It costs money per request, and its answers may not be stored. |
| `OsmSharp` for the file | Its last stable version is from 2019. |
| A tool such as `osmium` beside the API | A native program to install, update and call on every server. |
| Changing the entries in place | The next refresh would undo every correction, and the two licences would be mixed. |

## Tradeoffs

- **Anybody can edit OpenStreetMap.** An entry with a banned word is passed over, people can report a place, and staff hide it for good. A wrong entry can still be shown until then.
- **How complete Nepal is, was not measured.** The download was not reachable from where this was built. The first import has to be looked at before launch, by category and by district.
- **An entry can be a week old.** The app shows when it was last checked.
- **A reader of its own has to be maintained.** The format has not changed in years, and the tests hold a file that another program wrote.
- **A lost entry leaves the list by itself**, also when a mapper deleted it by mistake. It returns with the next refresh that finds it, and staff look at those that people use.

## Rollout

Migrations 037 and 038 only add and widen. The role `wecan_places` and `ConnectionStrings:WeCanPlaces` are required while the token server is on. Without `Places:SourceUrl` the API runs and imports nothing. Places stays switched off until the team looked at the first import.

## Rollback

Return to the previous API version. It ignores the new tables. Corrections stay and count again with the next attempt.
