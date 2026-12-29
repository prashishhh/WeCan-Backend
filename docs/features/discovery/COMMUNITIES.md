# Discovery D11 — communities

Step D11 lets a person open a group around a topic, with members, roles and a check by staff before others see it. It follows section 9 of the [requirements](DISCOVERY_REQUIREMENTS.md) and decisions C18, C25, C26, C27 and C33. Members write posts and replies, and make [activities](ACTIVITIES.md#activities-of-a-community) for the community. They also make [events](EVENTS.md#events-of-a-community) for it. A cover image comes with step D12.

## Operations

| Operation | Route | Answer |
| --- | --- | --- |
| BrowseCommunities | `GET /api/v1/communities?category=&area=&scope=&cursor=&limit=` | 200 `{"items": [card], "nextCursor"}`, the newest first |
| CreateCommunity | `POST /api/v1/communities` | 201 `{"communityId"}`, a draft |
| GetCommunity | `GET /api/v1/communities/{communityId}` | 200 `{"card", "description", "rules", "owner", "refusal", "waitingRequests", "closesAt", "newCover", "saved"}` |
| UpdateCommunity | `PUT /api/v1/communities/{communityId}` | 204 |
| SetCommunityCover | `PUT /api/v1/communities/{communityId}/cover`, a form with `file` | 204, the picture [waits for staff](PHOTOS.md#covers) |
| RemoveCommunityCover | `DELETE /api/v1/communities/{communityId}/cover` | 204 |
| SubmitCommunity | `POST /api/v1/communities/{communityId}/publish` | 204 |
| CloseCommunity | `POST /api/v1/communities/{communityId}/close` | 204 |
| JoinCommunity | `POST /api/v1/communities/{communityId}/join` | 200 `{"status"}`: `accepted` or `pending` |
| LeaveCommunity | `POST /api/v1/communities/{communityId}/leave` | 204 |
| InviteToCommunity | `POST /api/v1/communities/{communityId}/invitations` `{"userId"}` | 204 |
| TransferCommunity | `POST /api/v1/communities/{communityId}/transfer` `{"userId"}` | 204 |
| ListCommunityMembers | `GET /api/v1/communities/{communityId}/members?status=` | 200 `{"items": [{"person", "role", "status", "since"}], "nextCursor"}` |
| AcceptCommunityMember | `POST /api/v1/communities/{communityId}/members/{userId}/accept` | 204 |
| DeclineCommunityMember | `POST /api/v1/communities/{communityId}/members/{userId}/decline` | 204 |
| RemoveCommunityMember | `POST /api/v1/communities/{communityId}/members/{userId}/remove` `{"ban"}` | 204 |
| ChangeCommunityRole | `PUT /api/v1/communities/{communityId}/members/{userId}/role` `{"role"}` | 204 |
| ListCommunityPosts | `GET /api/v1/communities/{communityId}/posts?cursor=&limit=` | 200 `{"items": [post], "nextCursor"}`, the newest first |
| CreateCommunityPost | `POST /api/v1/communities/{communityId}/posts` `{"clientPostId", "text"}` | 201 `{"postId"}` |
| GetCommunityPost | `GET /api/v1/communities/posts/{postId}` | 200 `{"postId", "communityId", "author", "text", "writtenAt", "replies", "canDelete"}` |
| DeleteCommunityPost | `DELETE /api/v1/communities/posts/{postId}` | 204 |
| ListCommunityReplies | `GET /api/v1/communities/posts/{postId}/replies?cursor=&limit=` | 200 `{"items": [reply], "nextCursor"}`, the oldest first |
| CreateCommunityReply | `POST /api/v1/communities/posts/{postId}/replies` `{"clientReplyId", "text"}` | 201 `{"replyId"}` |
| DeleteCommunityReply | `DELETE /api/v1/communities/replies/{replyId}` | 204 |
| MarkCommunityRead | `PUT /api/v1/communities/{communityId}/read` `{"postId"}` | 204 |

The card holds `cover` with the links to the approved [cover](PHOTOS.md#covers), or null. `newCover` is one that waits or was refused, with `state`, `refusal` and `links`, for the owner and admins only.

All need the scope `discovery:use` and an account that may use Discovery, as described in [DISCOVERY_PROFILE.md](DISCOVERY_PROFILE.md#who-may-use-it), and share its limit of 120 requests a minute. While Communities is [switched off](SHARED_PARTS.md#feature-switches), every route answers 404. Lists have [pages](SAFETY.md#lists-in-pages).

## What an owner enters

| Field | Rule |
| --- | --- |
| `name` | Up to 80 characters on one line |
| `description` | Up to 1,000 characters |
| `rules` | Up to 2,000 characters |
| `category` | A code from `GET /api/v1/discovery/categories` |
| `scope` | `local`, `regional` or `global` |
| `areaCode` | A city or municipality. Required for `local`, possible for `regional`, refused for `global`. |
| `visibility` | `public`, `private` or `invite_only` |
| `joining` | `open`, or `approval` when an admin answers each person |

- A wrong value answers 400 `invalid_input` with `field`.
- Strangers read these texts. They refuse phone numbers, email addresses and links with `contact_details_not_allowed`, as a safety default for the owner to confirm, and [banned words](SAFETY.md#banned-words) with `text_not_allowed`. Both name the `field`.
- A change sends every field again. The owner and admins can make it. In an active community, [new texts wait for staff](CONTENT_CHANGES.md) while others see the approved ones.
- A person creates one community in 24 hours (C33). Closing, leaving or handing it over makes no room for another. The next one answers 429 `rate_limited` with `Retry-After`.

## States

```text
draft → waiting_for_check → active        staff approve it
waiting_for_check → draft                 staff refuse it, with a message for the owner
active → read_only → active               it lost its owner, and staff named another
any → closed                              by its owner, after 30 days without one, or by staff
```

- Only the owner sees a draft. It can be written before staff approved a photo; sending it needs the finished setup with an approved photo (409 `profile_incomplete` with `missing`).
- While staff look at it, nothing in it can change (409 `waiting_for_check`), so they decide about exactly what will be shown.
- A refused draft carries what staff wrote in `refusal`, for its owner only. It can be changed and sent again.
- Closing cannot be undone. Waiting requests and invitations end, and members can still read it.
- Repeating an action gives the same answer.

## Who sees a community

| Person | `public` | `private` | `invite_only` |
| --- | --- | --- | --- |
| Everyone | In the list, with its description, rules, owner and number of members | The same | Nothing |
| A person who asked or was invited | The same | The same | The same as members, without the members |
| Members | Also who is in it | Also who is in it | Also who is in it |
| Banned people | Nothing | Nothing | Nothing |

- What members write is open to everyone in a `public` community, and to its members in the other two.
- Looking around needs no finished setup (C5).
- The owner and members are named by their display name. The username and the photo are there only while the person [appears in People](PEOPLE.md) for the reader, so a hidden person stays hidden.
- A block does not hide a community, because it belongs to many people. The two people do not see each other's profile in it.
- A closed community is there for its members only.
- Everything a person may not see answers 404 `not_found`. A person who sees the community but lacks the role gets 403 `role_required`.

## Roles

| Permission | Member | Moderator | Admin | Owner |
| --- | --- | --- | --- | --- |
| See who is in it, write, make activities and events for it, leave | ✓ | ✓ | ✓ | ✓ |
| Delete the posts and replies of others | | ✓ | ✓ | ✓ |
| Edit it, invite, answer requests, remove members and moderators | | | ✓ | ✓ |
| Remove admins, change roles, hand it over, close it | | | | ✓ |

- There is always exactly one owner in an active community. A database constraint holds this.
- An owner who wants to go hands the community over first (409 `owner_must_transfer`) and stays as an admin. An owner who is alone closes it by leaving.
- Two transfers at the same moment give one owner (tested).

## Joining

```text
(none) → accepted                open joining, or an invitation
(none) → pending → accepted      an admin accepts
pending → declined               an admin declines
accepted → removed or banned     an admin or the owner
pending, accepted, invited → left     by the person
```

- Joining needs a finished setup with an approved photo. The person may be hidden in People.
- A declined person can ask again after 30 days (409 `request_closed` until then).
- A removed person can ask again at once, but always needs an admin's yes, also in an open community.
- A banned person does not find the community any more. Only an invitation lifts a ban.
- Owners and admins invite their own [connections](CONNECTIONS.md). An invited person is in as soon as they join. A refused invitation can be repeated after 30 days (409 `already_invited` until then).
- A block between the two people takes an open invitation back.

## Posts and replies

- Text only: a post up to 2,000 characters and a reply up to 1,000. There are no likes, and a text is not edited but deleted and written again.
- [Banned words](SAFETY.md#banned-words) are refused with 400 `text_not_allowed`. Links and phone numbers are allowed, because members write to each other.
- Writing needs membership (403 `role_required`), an approved photo (409 `profile_incomplete`) and an active community: 409 `not_open` before staff opened it, `read_only` without an owner, `community_closed` at the end.
- The app gives each text a random identifier. Sending again with the same one saves nothing new and returns the first one, so a lost answer never leads to two posts.
- A person writes 20 posts and 100 replies in 24 hours, in all communities together. A deleted one still counts. The next one answers 429 `rate_limited` with `Retry-After`.
- An author deletes their own texts at any time, also after leaving. Moderators, admins and the owner delete those of others. The text is gone for good.
- A deleted post stays as an empty place while replies to it are left, so the words of others keep their sense. Nobody replies to it any more (409 `post_deleted`). A deleted reply leaves an empty place too.
- After a block, neither person reads the other's posts and replies. Everyone else reads both.
- `authorRole` on a post and a reply is the role its author has now: `owner`, `admin`, `moderator` or `member`. It is null after they left or were removed, and for a deleted text. Whoever reads the text reads the role (C56).
- `newPosts` on a card tells a member how many posts of others came since the last one they marked as read, or since they joined. It stops at 100. Nobody learns what another person has read.

## The check by staff

Every new community waits for staff (C18). It is in their [waiting list](REPORT_REVIEW.md#the-waiting-list) as `content_check` with `targetType` `community`. The same operations serve the [first event](EVENTS.md#the-check-of-a-first-event) of an organizer and every [opportunity](OPPORTUNITIES.md#the-check-by-staff).

| Operation | Route | Who | Answer |
| --- | --- | --- | --- |
| GetContentCheck | `GET /api/v1/staff/checks/{checkId}` | Staff | 200 what the owner sent, who they are, how often it was refused before, and `current` for a [change](CONTENT_CHANGES.md#for-staff) |
| ApproveContent | `POST /api/v1/staff/checks/{checkId}/approval` | Staff | 204 |
| RefuseContent | `POST /api/v1/staff/checks/{checkId}/refusal` `{"message"}` | Staff | 204 |
| GetOwnerlessCommunity | `GET /api/v1/staff/communities/{communityId}` | Staff | 200 the community, its former owner and up to 50 members who could take over |
| NameCommunityOwner | `POST /api/v1/staff/communities/{communityId}/owner` `{"userId", "reason"}` | Staff | 204 |

- `message` is read by the owner, up to 500 characters. `reason` is for the team only.
- One of two decisions at the same moment counts, and a check that its owner took back is gone (tested).
- Nobody decides about a community of their own, of the team or of a connection, as described in [who may decide about whom](REPORT_REVIEW.md#who-may-decide-about-whom).
- Each decision joins the [record of actions](STAFF_ACCOUNTS.md#record-of-actions) with the community it was about.

## When an owner's account ends

When an account is deactivated, suspended, banned or about to be deleted, a database trigger acts at once:

- The admin who has had that role the longest becomes the owner and is told (C26).
- Without an admin, the community becomes read-only: people read it, and nobody joins or writes. It is in the waiting list of staff as `ownerless_community`. They ask a member and name them as the owner. After 30 days without one it closes by itself. `closesAt` tells members when.
- Drafts and checks of the person end, and so do their requests and invitations elsewhere.
- Their membership in the communities of others stays while the account can still come back, and goes when a deletion completes. A former owner does not get the role back.

## Notifications

| `type` | Told | Taken back when |
| --- | --- | --- |
| `community_approved`, `community_refused` | The owner | — |
| `community_change_approved`, `community_change_refused` | The owner or admin who sent the [change](CONTENT_CHANGES.md) | — |
| `community_changed` | The members, when staff approved a change | — |
| `community_cover_approved`, `community_cover_refused` | The owner or admin who added the cover | — |
| `community_requested` | The owner and every admin, once while anybody waits | Nobody waits any more, or the person loses the role |
| `community_accepted` | The person | — |
| `community_invited` | The invited person | It is answered or taken back |
| `community_role_changed` | The person with a new role, also a new owner | — |
| `community_replied` | The author of a post, about the newest reply only | The post is deleted |

`subjectId` is the community, and for `community_replied` the post. An author who cannot read the community or the other person any more is not told. A person who is declined or removed gets no notification. They see it when they open the community.

## Reports and saved items

- The [report](SAFETY.md#reports) target `community` is for everyone but its owner. It copies the owner's public profile with the name, description, rules and cover. "Hide content" by [staff](REPORT_REVIEW.md) closes the community and shows it to nobody, its members included.
- The targets `community_post` and `community_reply` are for everyone who can read the text but its author. The report copies the text, its time and the name of the community. "Hide content" deletes the text.
- A community can be [saved](SHARED_PARTS.md#saved-items). The list shows its name, category, area and cover while the person may see it.

## Data

Migration `033_communities.sql` adds the tables below, functions and a trigger, and widens notifications, reports, the waiting list and the record of actions. Migration `034_community_posts.sql` adds posts, replies and the link from an activity. An older API version keeps working beside both.

| Data | Purpose | Seen by | Kept until |
| --- | --- | --- | --- |
| Community: texts, area, choices, state, founder | The group itself | See [above](#who-sees-a-community) | For good once it was open. A draft goes with its owner's account, or 30 days after it was closed. |
| Member: role, state and times | Who is in it, and requests | Members for members, admins for the rest | The person's account is deleted. The row of a person who left or was declined goes after 30 days. A removal or ban stays, so it keeps its effect. |
| Post and reply: text, author, times | What members write | See [above](#who-sees-a-community) | The text until it is deleted, or its author's account is (C27). An empty post without replies goes 30 days later. |
| Read marker: a time | `newPosts` | The member | They leave the community |
| Check: a copy of what was sent, the decision | Judging new content | Staff | 12 months after the decision, or until the owner's account is deleted |

The founder and former owner are identifiers only, and name nobody after the account is deleted. Logs never contain a text or a person.

The new role `wecan_communities` in [tools/sql/communities-role.sql](../../../tools/sql/communities-role.sql), connected through ConnectionStrings__WeCanCommunities, cannot open a community or change its state, and reaches no birth date, full name, contact, block, message, report or check. The API requires it while the token server is on. [registration_checks.sql](../../../tests/WeCan.Api.IntegrationTests/registration_checks.sql) asserts it.

## For later steps

| Part | Use |
| --- | --- |
| `wecan.content_checks` with `send_check`, `withdraw_check` and `decide_check` | The check of a first [event](EVENTS.md) and of every [opportunity](OPPORTUNITIES.md). Each adds its target type and what opens it. |
| `wecan.may_link_community`, `wecan.community_link` and `PlanCommunity` | Who may make a plan for a community, and which viewer reads its name. [Events](EVENTS.md) use the same. |
| `GroupPerson` with `GroupPersonSql` | How a person is named in a group, with the photo and username only when the reader may see them |

## App review

- Every community, post, reply and person can be reported, and every person blocked. Staff check a community before others see it and act on reports within 24 hours (Apple guideline 1.2).
- The rules of each community are shown before a person joins.

## Local testing

After pulling, run `bash tools/local-db.sh reset`. It applies migrations 033 and 034, creates the role and adds ConnectionStrings__WeCanCommunities to `.env` without changing other values. Switch Communities on as shown in [SHARED_PARTS.md](SHARED_PARTS.md#feature-switches). An owner with an approved [photo](PHOTOS.md#local-testing), a connected second person and a [staff account](STAFF_ACCOUNTS.md#local-testing) are needed. Then use the Postman folder "22. Communities".
