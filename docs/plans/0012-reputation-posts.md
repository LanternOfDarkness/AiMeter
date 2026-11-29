# Reputation before the SignPath application — launch plan and post drafts

**Date:** 2026-11-25
**Status:** Drafts only. Nothing here has been posted. Every post must be published by the
maintainer from his own accounts.
**Related:** `docs/plans/0008-signpath-code-signing.md` (step 5, *Reputation*).

## Why this exists

SignPath Foundation asks for "links or information showing the project is widely used or
trusted". Today the citable evidence is: 2 stars, 0 forks, 31 release downloads across 9
releases (v1.0.0 → v2.1.0, 2026-07-11 → 2026-11-19), no public discussion, no write-up.
Posts are the only lever that produces citable artifacts in weeks rather than months.

Honest expectation: a 2-star repo's first launch post usually gets 0–10 upvotes and dies.
The goal is **not virality**; it is 3–5 real threads with real replies, one durable write-up,
and a few hundred downloads — enough for a reviewer to click through and see people using
and discussing the app. If a post does go wide, that is a bonus.

## Ground rules

- **Post as the author.** "I built this", link the repo. Never a sockpuppet, never "found
  this cool app".
- **No vote or star requests**, no paid promotion, no bought downloads. Hacker News and
  Reddit detect and ban it; a reviewer who notices it kills the application.
- **Never invent numbers, quotes or testimonials.** The only real numbers are GitHub's.
- **One channel per day.** Rewrite per community; identical text across subs reads as spam.
- **Read each community's rules on the day of posting.** Several large subs restrict
  self-promotion to weekly threads or require account age/karma. If in doubt, ask the mods
  first or skip the channel. Do not argue with a removal.
- **Expect the SmartScreen question** on every channel. Answer with the hash and the signing
  status; never tell anyone to disable SmartScreen.

## Prerequisites (before the first post)

| # | Item | Status |
|---|---|---|
| 1 | Repo topics (12) and a keyword-rich description | Done 2026-11-25 |
| 2 | **Demo GIF** — 8–12 s, 1200×675, < 8 MB, shows Compact → Taskbar → Deskband, a countdown ticking, and a layout switch. Record with ScreenToGif, 12 fps, optimize. This is the single highest-leverage asset; without it Reddit and X posts get no traction. | **Missing** |
| 3 | Pin the v2.1.0 release; its notes carry a screenshot, the SHA-256 and the SmartScreen note — it is the landing page for every link. | To check |
| 4 | GitHub Discussions enabled (optional): gives questions a home and adds a public "community" artifact. `gh api -X PATCH repos/LanternOfDarkness/AiMeter -F has_discussions=true` | Optional |
| 5 | Canned SmartScreen reply (below) | Ready |

## Schedule

| Week | Day | Channel | Asset |
|---|---|---|---|
| 1 | Mon | dev.to write-up (long-form, canonical) | screenshots, repo link |
| 1 | Wed | Show HN | homepage URL, GIF in first comment not possible → homepage must show it |
| 1 | Thu | r/ClaudeAI | GIF + text |
| 2 | Tue | r/Windows11 (deskband angle) | GIF |
| 2 | Thu | OpenCode Discord showcase channel | GIF + one paragraph |
| 3 | Mon | X thread + Bluesky | GIF |
| 3 | Wed | r/SideProject, r/coolgithubprojects | GIF |
| ongoing | daily 15 min | Answer existing threads (see below) | none |

Post times: Hacker News Tue–Thu 07:00–09:00 US Pacific, and stay available for three hours.
Reddit weekday mornings US time. Do not post two channels on the same day.

## Drafts

### 1. Show HN

**Title (75 chars):**

```
Show HN: AiMeter – Claude and OpenCode usage limits in the Windows taskbar
```

**URL:** `https://lanternofdarkness.github.io/AiMeter/`

**First comment:**

```
Author here. I use Claude and OpenCode daily and kept losing track of the 5-hour window and
the weekly cap, so I built a small tray app that keeps them on screen.

You sign in to claude.ai / opencode.ai once in an embedded browser. The app reads the same
usage numbers the web UI shows and draws them in three places: a floating always-on-top
strip, thin columns docked over the taskbar, or a deskband inside the Windows 11 taskbar
itself. Bars can be coloured by fixed thresholds, a gradient, or by whether you are ahead of
the reset clock. If a provider cannot be reached, the last values stay visible, dimmed and
marked stale.

Windows 11 24H2+ x64, one portable exe, MIT. No telemetry: the only network calls are to the
providers you signed in to, plus a daily GitHub release check you can turn off. It is not
code-signed yet, so SmartScreen warns on first run; the SHA-256 is in the release notes.

Happy to answer questions about hosting a window inside the taskbar, or about how the
provider data is read.
```

Rules: no "please upvote"; reply to every comment; if it dies, do not repost for at least
six months.

### 2. r/ClaudeAI

Check the sidebar first: if self-promotion is restricted, use the weekly thread or skip.

**Title:**

```
I made a Windows widget that shows Claude's session and weekly limits without opening the usage page
```

**Body:**

```
I kept opening claude.ai/settings/usage in the middle of work, so I built AiMeter: a small
always-on-top strip with % left and a reset countdown for the 5-hour session, the weekly cap
and Extra Usage ($ used / $ limit, or the prepaid balance on Unlimited).

- One-time login in an embedded browser. The session stays in a local WebView2 profile; the
  app stores only a "logged in" marker, no password.
- Also tracks OpenCode's Go limits (rolling / weekly / monthly) if you use it.
- Offline-safe: last known values stay on screen, dimmed, with their age.
- Free, MIT, single portable exe, Windows 11 24H2+.

It is unsigned for now, so SmartScreen warns on first run (More info → Run anyway); the
SHA-256 is in the release notes. Screenshot above, download and source:
https://github.com/LanternOfDarkness/AiMeter

Feedback I would find most useful: is the weekly cap or the session window the number you
actually watch? And which other providers would be worth adding?
```

### 3. r/Windows11 (deskband angle)

The audience cares about the taskbar technique, not about AI quotas. Lead with that.

**Title:**

```
I built a deskband that puts live usage bars inside the Windows 11 taskbar
```

**Body:**

```
Not a mockup: the bars are a WPF window hosted in the taskbar band, kept clear of the Start
button, app buttons and the notification area. It recovers from Explorer restarts, DPI
changes and monitor changes, and it switches to a vertical layout when the taskbar is docked
left or right.

The app itself is AiMeter (AI usage limits for Claude/OpenCode, free, MIT, Windows 11 24H2+),
but the interesting part for this sub is the hosting. Happy to answer questions about what
broke and how it is handled. Screenshot/GIF above, source:
https://github.com/LanternOfDarkness/AiMeter
```

### 4. OpenCode community

Verify the current showcase channel/server rules first (Discord `#showcase` or the repo's
"Show and tell" Discussions category). Do not DM strangers.

```
Built a Windows tray app that shows OpenCode Go usage (rolling / weekly / monthly) next to
Claude's, as bars in the taskbar. One-time login, local only, MIT. Not affiliated with
OpenCode — if a console change breaks the numbers I will fix it. Screenshot + download:
https://github.com/LanternOfDarkness/AiMeter
```

### 5. dev.to write-up (the durable artifact)

**Title:** `Reading Claude's usage limits without an API: a Windows tray widget`
**Tags:** `windows, dotnet, wpf, showdev`
**Canonical:** none needed; link the repo and the site at the end.

Outline — verify every technical claim against the source before publishing, and do not
describe endpoints as "reverse engineered" if the app simply reads the usage page:

1. The itch: quota anxiety and the cost of opening the usage page mid-task.
2. Why not an API key: consumer plans expose limits in the web UI, not a public usage API;
   the app reuses the user's own browser session instead of asking for credentials.
3. Reading the numbers: which metrics map to which UI values, and how reset times are parsed.
4. Three window hosts: floating strip, taskbar overlay, deskband — what each one costs in
   complexity (DPI, Explorer restarts, click-through over games).
5. Failing gracefully: stale snapshots, why blanking the widget is worse than showing old
   data.
6. Self-update without a server: GitHub Releases, SHA-256 + embedded version check, rollback
   to `AiMeter.exe.old`.
7. What I would do differently, and the signing situation (SmartScreen, SignPath
   application).
8. Links: repo, site, privacy policy.

This post is what a SignPath reviewer can actually read as a "write-up"; the social posts
are pointers to it.

### 6. X / Bluesky thread

```
1/ Claude's 5-hour window is easy to lose track of. AiMeter keeps session, weekly and Extra
Usage bars on screen on Windows — floating, over the taskbar, or inside it. v2.1.0, free,
MIT. [GIF]
```

```
2/ It reads the same numbers as claude.ai/settings/usage through a one-time login in an
embedded browser. Local only, no telemetry. Also tracks OpenCode Go limits.
```

```
3/ Unsigned for now, so SmartScreen warns on first run (More info → Run anyway; hash in the
release notes). Signing application in progress. Feedback welcome:
https://github.com/LanternOfDarkness/AiMeter
```

Bluesky: same text, split into two posts, no hashtags.

### 7. r/SideProject / r/coolgithubprojects

```
AiMeter — a Windows tray widget for AI usage limits (9 releases since July)

I built this because I kept hitting Claude's 5-hour limit mid-task. It shows session, weekly
and Extra Usage bars, plus OpenCode Go usage, in a floating strip, over the taskbar, or
inside the taskbar as a deskband. Offline-safe, notifications, self-update with hash
verification. MIT, portable exe, Windows 11 24H2+.

Looking for feedback on the deskband layout and on which metrics to show by default.
https://github.com/LanternOfDarkness/AiMeter
```

## The channel that actually works: answering existing threads

Launch posts spike and fade. Most installs will come from answering people who already have
the problem:

- Search Reddit/HN/OpenCode Discord for "claude usage limit", "5 hour limit", "weekly limit
  widget", "opencode go usage", "taskbar usage widget".
- Answer the question first; link the app only when it is the answer, and say you wrote it.
- 15 minutes a day. Never bump old threads, never post the same reply twice.

## Evidence to collect for SignPath

Snapshot weekly into the table below. GitHub traffic only keeps 14 days, so it must be
captured as it happens.

```bash
gh api repos/LanternOfDarkness/AiMeter --jq '{stars:.stargazers_count,forks:.forks_count}'
gh api repos/LanternOfDarkness/AiMeter/releases --paginate \
  --jq '[.[].assets[].download_count] | add'
gh api repos/LanternOfDarkness/AiMeter/traffic/views
gh api repos/LanternOfDarkness/AiMeter/traffic/popular/referrers
```

| Date | Stars | Forks | Downloads (total) | Views (14 d) | Top referrer | Public threads |
|---|---|---|---|---|---|---|
| 2026-11-25 | 2 | 0 | 31 | — | — | none |

Also keep: the URLs of every thread/post that got replies, the write-up URL, and the
changelog (active maintenance). Screenshot GitHub Insights → Traffic before the 14-day
window rolls over.

## Decision gate (heuristic, owner decides)

Apply when at least two of these are true, otherwise the application repeats today's weak
spot with more links but the same substance:

- 3+ public threads about AiMeter, at least one with real back-and-forth;
- 150+ total release downloads (5× today) and a visible non-zero traffic graph;
- a published write-up plus a pinned release with a demo GIF;
- a winget package (see below);
- two more consecutive months of releases.

## Optional, high value: winget

The signing plan lists winget as out of scope. Reconsider: `winget install` is a trust and
discovery channel that shows up in the same search results as the app, and a manifest in
`microsoft/winget-pkgs` is a public, third-party-reviewed artifact — stronger evidence than
any Reddit thread. It also removes the "download an exe from a random GitHub repo" objection.
Requires: stable versioned releases, a fixed installer URL, and a publisher identity. Decide
separately; do not start it in the same week as a launch post.

## What this does not fix

The numbers stay small. One HN thread with six comments is still a small project. The
application should be sent when the links above exist and the signing prerequisites
(CI build, code-signing policy page, MFA) are in place — not before, and not with manufactured
engagement.
