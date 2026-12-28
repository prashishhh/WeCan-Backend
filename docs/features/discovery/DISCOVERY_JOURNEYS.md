# Discovery user journeys

**Approved, 2026-12-24.** These journeys follow the client's guide and the rules in the [requirements](DISCOVERY_REQUIREMENTS.md). Confirmed decisions are named, such as C5. The names are fictional examples, not real users or places.

Each journey has a first time, a returning visit, other paths and edge cases. "Setup" means filling in the Discovery profile.

## 1. First-time Discovery onboarding

The order is confirmed: look around first, set up when needed (decision C5). The required fields are confirmed too (decision C6). Staff check the photo before others see it (decision C7).

**Asha has just signed up and signed in.**

1. Asha opens Discovery. A short welcome says what it is for and that nobody can see Asha yet.
2. Asha picks an area from a list. GPS is not requested.
3. The home screen shows places, events, communities, opportunities and public activities in that area. People and NOW show what they do and a "Set up" button.
4. Asha taps People, or tries to join, register, apply or create something. Setup opens and says why it is needed.
5. Asha chooses what they are looking for and their interests, writes a short bio and adds 1 to 4 photos (decision C35). All of these are required, and one photo is enough. Languages and showing their age are optional.
6. A preview shows exactly what others will see.
7. The photos wait for a staff check, up to 24 hours. Asha can look around meanwhile, and gets a notification with the result.
8. Asha chooses to appear in People, or to stay hidden. Nothing is chosen in advance. The choice is recorded as consent.
9. The app returns to what Asha was doing. Joining, applying and sending requests open once one photo is approved.

**Other paths**

- Asha skips setup. Browsing still works, and the app does not ask again until an action needs it.
- Asha finishes setup but stays hidden. They can browse People, and join activities, events and communities, where members see their display name. Before sending a connection request, the app asks Asha to appear in People (decision C13).
- Staff refuse the photo. The app says why and asks for another one.
- The file is not an image or is too large. The app says why and asks for another one.
- Someone reports the photo later. Staff can remove it. If it was the only one, Asha has to add another before taking part again.
- Asha's city is not in the list. They pick the nearest one.

**Edge cases**

- The app closes half-way: saved answers are kept, and Asha stays hidden.
- An old account has no birth date: Discovery explains that it is not available and points to support.
- The account is suspended while setup is open: the next step is refused.

## 2. Returning to Discovery

1. The home screen opens with the saved area, a running NOW session if there is one, and unread notifications.
2. **My Discovery** lists waiting requests, coming plans, communities and applications.
3. Filters are remembered when going back from a detail page.

**Other paths**

- Changing the area changes the lists at once. Existing plans and memberships stay.
- Hiding the profile removes the person from People and ends a NOW session. Connections, chats and plans stay.
- After reactivating an account, the profile stays hidden until the person turns it on again *(suggested)*.

**Edge case:** a saved item was cancelled or hidden. It shows as "no longer available", without a reason.

## 3. People

**Asha moved to Bharatpur and wants friends who like photography.**

1. People opens with Asha's intents chosen. It shows people from all of Nepal, nearer ones first where they match equally well, each with their city and a rough distance (decision C30).
2. Asha filters by photography and opens Bikash's profile.
3. Asha sends a request with a short introduction.
4. Bikash gets a notification, sees Asha's profile and the introduction, and accepts.
5. Both get a chat and appear in each other's connections.

**Returning:** Asha sees sent and received requests, and connections, in one place.

**Other paths**

- Bikash declines. Asha gets no notification, and the request no longer shows as waiting. Asha can ask once more after 30 days. If Bikash declines again, only Bikash can restart contact.
- Asha cancels before an answer. The request disappears for Bikash.
- Nobody answers for 14 days. The request expires.
- Bikash had already asked Asha. Asha sees that request and can accept it.
- Later, either removes the connection, and the chat becomes read-only *(suggested)*.

**Edge cases**

- Bikash hides their profile while Asha has it open: sending gives "not available".
- Bikash blocks Asha: Asha sees the same "not available", with no hint.
- Nobody matches: the app offers a wider area or other interests.

**With cards (decision C49)**

1. Asha switches from the list to [cards](SWIPING.md) and sees one person at a time, the best fitting first.
2. Asha swipes left on Riya. Riya is not told, and the card stays away for 30 days. Asha can undo it.
3. Asha swipes right on Bikash. Bikash is not told.
4. Later Bikash swipes right on Asha. Both are connected, the chat opens, and Asha gets a notification.
5. Asha does not want to wait for Suman, and sends a request with an introduction instead.

## 4. WE CAN NOW

**Suman has 90 minutes free for coffee. Riya is looking for company.**

*Suman*

1. Opens NOW and chooses socializing, coffee, 90 minutes, an area, and who can see it: people nearby or only connections (decision C14).
2. Sees a preview of the card and starts the session.
3. Gets Riya's invitation, looks at their profile and accepts. The card disappears for everyone else (decision C15).
4. They agree on a public café in the chat.
5. Ends the session, or lets it end by itself.

*Riya*

1. Opens NOW and sees fitting sessions with the time left.
2. Opens Suman's card and sends an invitation with a short note.
3. Gets a notification when it is accepted, and the chat opens.

**Returning:** a running session shows its time left on the home screen. Starting again offers the last choices.

**Other paths**

- Suman pauses. The card disappears and waiting invitations stay until the session continues or ends.
- Suman declines. Riya gets no notification.
- Riya cannot come after all and cancels the accepted invitation. Suman is told, and the session is paused. Suman shows it again for the time that is left.
- Suman has to meet somebody else and shows the session again. Riya is told, and the chat stays open.
- They enjoy themselves. Suman gives the session 30 more minutes.
- Suman turns the plan into an activity. The form is filled in, and nobody is added.
- After meeting, the chat shows that it closes in 24 hours. Riya sends a connection request, Suman accepts, and the chat stays open.
- Nobody sends a request. After 24 hours the chat is read-only.

**Edge cases**

- Riya's app shows a card that has just ended: the invitation is refused with "this has ended".
- Suman starts a session on a second phone: the running one is shown instead.
- Suman blocks Riya during the session: the card and chat close for Riya at once.
- No sessions nearby: the app offers to start one, or shows activities for today.

## 5. Activities

**Bikash wants to play badminton on Saturday with three others.**

*Host*

1. Taps Create and enters a title, category, time, place, group size, joining rule and a cost note. The meeting place is shown only to accepted members unless Bikash changes that (decision C16).
2. Saves a draft or publishes it after a preview.
3. Gets join requests, looks at each profile, and accepts or declines.
4. Talks with the members in the group chat.
5. After the end time, the activity completes by itself.

*Participant*

1. Filters by sport and date and opens the activity.
2. Reads the host, rules and cost, and asks to join.
3. When accepted, sees the group chat and the meeting details.
4. Gets a reminder and goes, or leaves the activity.

**Returning:** hosted and joined activities, with their dates and waiting requests, are in My Discovery.

**Other paths**

- Open joining: the participant is accepted at once while seats remain.
- Bikash changes the time. Every member is told and can leave.
- Bikash invites connections to an invite-only activity. They can accept or decline.
- Bikash cancels. Members are told, and the chat closes later.

**Edge cases**

- Two people are approved for the last seat: one gets it, and Bikash sees "full" for the other.
- Bikash lowers the group size below the current members: refused.
- Someone asks to join after the start: refused.
- Bikash deletes or deactivates their account before Saturday. The activity is cancelled at once and the members are told (decision C25).

## 6. Events

**A student club holds a free technology meetup for 30 adults.**

*Organizer*

1. Creates the event with time, venue or online link, capacity and registration deadline.
2. Publishes it. A first event waits for a staff check, and the app says so. Later events appear at once (decision C17).
3. Watches registrations and sends an update to everyone registered.
4. The event completes after its end time.

*Attendee*

1. Filters events by date and category, and opens one.
2. Registers and gets a confirmation at once. No approval is needed.
3. Sees it in My Discovery and gets a reminder.
4. Attends, or cancels to free the seat.

**Returning:** coming and past events are in My Discovery.

**Other paths**

- The event is online. The link appears only after registering.
- The event belongs to a community and is for members only. Others never see it.
- Someone who cancelled registers again while seats remain.

**Edge cases**

- The last seat is taken while the page is open: "full", and no waiting list.
- A slow network sends the registration twice: one registration.
- The organizer cancels: everyone is told, and registration stops.
- Staff remove the event after a report: registered people are told it was cancelled, without the report's details.

## 7. Communities

**Nima wants to join a photography community.**

*Member*

1. Searches for photography and opens a community's public page.
2. Reads its description and rules and asks to join.
3. When accepted, reads posts, replies, and sees member-only plans.
4. Joins a monthly photo walk from the community page.

*Owner*

1. Creates a community with a name, rules, visibility and joining rule, and waits for staff approval (decision C18).
2. Answers requests and names admins or moderators.
3. Links activities and events, and moderates posts.
4. Hands over ownership before leaving.

**Returning:** Nima's communities show new posts since the last visit.

**Other paths**

- Open community: joining is immediate.
- Invite-only community: found only through an invitation.
- Nima leaves the community. Their posts stay under their name *(suggested)*, and they can delete them first. If Nima deletes their account, the posts are deleted with it (decision C27).
- An admin removes Nima. Access ends at once.

**Edge cases**

- Nima's request is still waiting: posting is refused.
- The owner blocks Nima: Nima stays a member until removed, but neither sees the other's posts.
- The only owner wants to leave: the app asks for a new owner first.
- The owner deletes or deactivates their account: the longest-serving admin takes over. With no admin, the community becomes read-only and closes after 30 days unless staff name an owner (decision C26).
- A private community's event is held at a public café: the café's page does not show it.

## 8. Places

**Maya looks for a quiet café to study.**

1. Opens Places, with the saved area chosen.
2. Filters by café and opens one.
3. Sees its address, facilities, source and when it was last checked.
4. Saves it, opens directions in the phone's map app, or looks at the public activities there.

**Returning:** saved places are in Saved.

**Other paths**

- Maya starts an activity from the place page. The place is already filled in.
- Maya reports wrong opening hours. Staff check the entry.

**Edge cases**

- OpenStreetMap is down: nothing changes for Maya, because WeCan stores the list.
- A place closed for good: staff hide it. Plans that used it keep its name as text, and their hosts are told.
- On launch day the other lists may be empty (decision C31). Each empty list offers all of Nepal or creating the first one.
- No places in the area: the app says so, without invented entries.

## 9. Opportunities

**A creative project needs a photographer. Priya is interested.**

*Publisher*

1. Creates a listing with a category, skills, work arrangement and deadline.
2. Sends it for a staff check. It appears once approved (decision C20), and each application gives a notification.
3. Reads the applications and accepts or declines each one.
4. Closes the listing when the place is filled.

*Applicant*

1. Filters by skill and opens the listing.
2. Taps Express interest and writes a short introduction.
3. Follows the status in My Discovery.
4. When accepted, continues in a private chat.

**Returning:** publishers see listings with new applications. Applicants see each status.

**Other paths**

- Priya withdraws before an answer.
- The deadline passes. The listing closes, and the publisher can still answer the applications that are waiting.
- The publisher accepts several people.

**Edge cases**

- Priya's app sends the application twice: one application.
- The listing closes while Priya is writing: "closed", and the text is kept on the phone.
- The listing asks for money: Priya reports it, and staff can remove it.
- The publisher blocks an applicant: the application is cancelled and no reason is shown.

## 10. Safety

1. From any profile, message, post, plan, listing or place, a person opens Report or Block.
2. Blocking works at once. The app confirms it only to the person who blocked.
3. A report asks for a reason and an optional note, then offers to block as well.
4. The person gets a notification when the report has been reviewed, without details of the action.
5. Settings list blocked people, who can be unblocked.

*Staff*

1. A reviewer signs in to a separate staff page and opens the oldest or most serious report.
2. They see the copied content and earlier reports about the same person.
3. They dismiss it, hide the content, warn or suspend, and write the reason.
4. The affected person is told what was done and how to appeal, on the [account page](../users/ACCOUNT_PAGE.md) when they cannot use the app.
5. Another reviewer answers the appeal.

**Edge cases**

- The content was deleted after the report: the copy remains for staff.
- Many people report one post: one case collects them.
- A reviewer is connected to the reported person: the manager takes the case.
- A person should be banned: staff suspend them and pass the case to the manager, who decides (decision C37).

## 11. Leaving

| Action | What others see | Can it be undone? |
| --- | --- | --- |
| Hide the profile | Not in People or NOW. Still in own chats and groups. | Yes, at any time |
| Deactivate the account | Gone from everywhere. Coming plans are cancelled. | Yes, by signing in. The plans stay cancelled. |
| Ask to delete the account | Gone from everywhere. Coming plans are cancelled. | Within 30 days. The plans stay cancelled. |
| Deletion completes | Profile, posts and messages deleted. Others see "Message deleted" (C27). | No |
