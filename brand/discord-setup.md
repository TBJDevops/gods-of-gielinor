# Setting up the Discord server

About 30 minutes. Copy the texts as they are.

## 1. Make the server

1. In Discord: **+** → **Create My Own** → **For a club or community**. Name: `Gods of Gielinor`. Icon: `discord/server-icon.png`.
2. **Server Settings → Enable Community**. Choose `#rules` and `#mod-log` when it asks for a rules and an updates channel. This switches on the welcome screen, announcements and onboarding.
3. **Server Settings → Server Profile**: description below. The banner (`discord/server-banner-960x540.png`) and the invite picture (`discord/invite-splash-1920x1080.jpg`) need boosts (level 2 and level 1). Skip them until then.
4. **Server Settings → Emoji**: upload the five pictures in `discord/emoji`. They become `:saradomin:`, `:zamorak:`, `:bandos:`, `:armadyl:` and `:zaros:`.

Description (Discord allows 120 characters):

> A free auto battler in Old School RuneScape's Gielinor. Pick a god, find a game, tell us what's broken.

## 2. Roles

Make them in this order, highest first.

| Role | Colour | Who | Rights |
|---|---|---|---|
| Developer | `#ff981f` | You | Administrator |
| Moderator | `#ffe030` | People you trust | Manage Messages, Timeout Members, Kick Members, Manage Threads, View Audit Log |
| Tester | `#7fd67f` | People who try new versions early | none extra |
| Saradomin | `#5596ff` | Chosen at joining | none |
| Zamorak | `#f04632` | Chosen at joining | none |
| Bandos | `#c4aa46` | Chosen at joining | none |
| Armadyl | `#78d2eb` | Chosen at joining | none |
| Zaros | `#b269ff` | Chosen at joining | none |
| Looking for game | `#a99c86` | Chosen at joining; may be pinged | none. Switch on "Allow anyone to @mention this role" |

For **@everyone**, switch off: Mention @everyone, Create Events, Manage anything. Two-factor sign-in for moderators: **Safety Setup → Require 2FA for moderator actions**.

## 3. Channels

| Category | Channel | What | Who writes |
|---|---|---|---|
| **START** | `#rules` | Rules below | Developer |
| | `#announcements` | Announcement channel, so others can follow it | Developer |
| | `#patch-notes` | One post per version | Developer |
| | `#play` | Links and how to start | Developer |
| **TAVERN** | `#general` | Everything | Everybody |
| | `#find-a-game` | "Three of us, need five." Slow mode 30 s | Everybody |
| | `#strategy` | Armies, items, champions | Everybody |
| | `#show-off` | Wins and screenshots | Everybody |
| **WORKSHOP** | `#bugs` | Forum. Tags: Windows, Browser, Phone, Balance, Fixed | Everybody |
| | `#ideas` | Forum. Tags: Unit, Board, Campaign, Interface, Planned, Not now | Everybody |
| | `#testers` | New versions first | Tester and up |
| **VOICE** | `Party 1` to `Party 3` | At most 8 people | Everybody |
| **STAFF** | `#mod-chat`, `#mod-log` | Hidden from others | Moderator and up |

Two forums instead of chat for bugs and ideas: every report keeps its own thread, and you can close it with a tag.

## 4. Joining

**Server Settings → Onboarding**, default channels: rules, announcements, play, general, find-a-game, bugs, ideas.

1. *Who is your god?* (one answer) Saradomin, Zamorak, Bandos, Armadyl, Zaros → gives the role. Use the emoji.
2. *Should we call you when people look for a game?* Yes → Looking for game. No → nothing.

**Safety Setup**: verification level Medium, AutoMod on for spam, mention spam and Discord's own word lists. Raid protection on.

## 5. Texts

### #rules

> **Welcome to Gods of Gielinor**
>
> 1. Be decent. No insults, hate, harassment or threats, in channels or in private messages.
> 2. Keep it clean. Nothing sexual, gory or illegal.
> 3. No spam or advertising. Show your own things in #show-off, once.
> 4. No cheats, bots or stolen accounts, and no selling or buying accounts or gold. In any game.
> 5. Found a way to cheat or break the server? Tell a developer in private, don't post it. You will be thanked by name if you like.
> 6. One topic per thread in #bugs and #ideas. Search first.
> 7. Moderators decide. If you think they are wrong, ask them calmly in private.
>
> Gods of Gielinor is not affiliated with, endorsed by or sponsored by Jagex Limited. RuneScape and Old School RuneScape are trademarks or registered trademarks of Jagex Limited in the United Kingdom and/or other countries.

### #play (pin it, with `discord/welcome-1200x400.png`)

> **Play now**
> 🌐 In your browser, on a computer, phone or tablet: *[website]*/play
> 🪟 For Windows, with automatic updates: *[website]*
>
> **First time?** Start a game against bots, about half an hour long. Or try the campaign, *The Dragon of Crandor*.
> **With friends?** Make an account, add them under Friends, and invite them to a party. Up to eight of you can play a private game.
> **Keep the recovery code** you get with your account. There is no e-mail address to send a new password to.
>
> Windows may warn you because the installer isn't signed by a company: *More info* → *Run anyway*. Only download it from our website.

### Welcome screen

> **Gods need followers.** Pick yours, find a game, and tell us what broke.

### First post in #announcements

See "Launch day" in [marketing.md](marketing.md).

### Top of #bugs (post guidelines)

> Tell us: what you did, what happened, what you expected. Windows, browser or phone? The version is at the bottom of the login screen. A screenshot helps more than a page of text.

### Top of #ideas

> What would you like to be able to do, and why? One idea per thread. "Not now" means not now: this is made by one person in the evenings.

## 6. Connect it to the game

1. Make an invite that never ends: right-click `#rules` → **Invite People** → **Edit invite link** → never expires, no limit.
2. Put it into `deploy/release.json` as `"discord"`, then run `python tools/site/build.py`. The website shows its Discord buttons from then on.
3. New versions into `#patch-notes` by themselves: **channel settings → Integrations → Webhooks → New Webhook → Copy URL**. In the *releases* repository on GitHub: **Settings → Webhooks → Add webhook**, paste the address with `/github` at the end, content type `application/json`, and choose only **Releases**. The webhook address is a secret: whoever has it can post in your name.

## 7. Before you open it

- Look at it with **Server Settings → Roles → … → View Server As Role** as a normal member: no STAFF channels, no writing in START.
- Two moderators in different time zones are enough to begin with.
- In the game, `/reports` in the chat shows what players reported. Look once a day.
