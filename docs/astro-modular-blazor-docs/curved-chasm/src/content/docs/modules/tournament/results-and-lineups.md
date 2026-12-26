---
title: Tournament results, line-ups and events
description: "Entering results, tables and advancement, live scores, goals and cards, line-ups with substitutions and the minutes played that are worked out on read."
sidebar:
  label: Results, line-ups and events
  order: 4
---

## Results

A result is the score of each side (goals, points or sets, from the sport profile) and, for a level knockout tie, the penalty
shoot-out. The rules (400 or 409 when broken): no draw in a sport without draws; a level single-leg knockout match, or a level
aggregate after the second leg, needs penalties where the sport has them; no penalties elsewhere; the first leg before the second.
Each match has its own `version`, so two scorers cannot overwrite each other. Needs `tournament.score`.

- **Tables** (`StandingsCalculator`): the sport's points. Teams level on points are ordered by their matches against each other
  (points, goal difference, goals), then overall goal difference, goals scored, and last the seed.
- **Advancement**: after each result, the sides `winner:<tie>`, `loser:<tie>` and `group:<name>:<place>` are filled in (a group once
  all its matches are played; a tie by score, aggregate, away goals if set, then penalties; a bye goes through). Correcting or
  clearing a result moves or empties them, unless a match that depends on it was already played (409: clear that one first).
- **Extra time**: `extraTime: true` for a knockout match that decides its tie, in a sport with extra time (400 otherwise); the public
  page marks the result "a.e.t.".
- Each result sends `tournament.result-recorded.v1`, and clearing sends `...-cleared.v1`.

## Live scores

`PUT .../matches/{matchId}/live` with `{ version, homeScore, awayScore, minute }` sets the running score of a match being played
(both teams known, no result yet; scores 0 to 999, minute 0 to 150, optional). Both scores null ends the live display. It is kept
apart from the result: it never counts in tables or the bracket, and recording or clearing the result clears it. The public pages
show it with a "Live" label and the minute, and the module publishes `tournament.live-score-changed.v1`.

## Goals and cards

A finished match may list its events, saved as a whole with the match `version` through `PUT .../events`. The `kind` is `goal`,
`penalty`, `own-goal`, `yellow` or `red`; `teamId` is the player's team; `minute` is 1 to 150; `player` and the optional `assist`
(only on a plain `goal`, and not the scorer) are names of at most 80 characters; `playerId` and `assistPlayerId` optionally link to a
roster player. Rules: the match needs a result; at most 100 events; the goals credited to a side (an own goal credits the other
side) cannot exceed its score, and correcting a score below the listed goals is refused; fewer goals than the score is fine. Clearing
the result clears its events. Each save sends `tournament.match-events-changed.v1`.

`GET /tournaments/{id}/scorers` returns top scorers (grouped by team and name ignoring case; a linked roster player counts as
one person however the name was spelled; ties share a rank; penalties count, own goals do not) and the discipline table (reds, then
yellows). The Results page shows the top ten and links each finished match to its Goals and cards page.

## Line-ups and minutes played

A team's line-up for a match is chosen from its squad for the tournament (its whole roster when no squad was set). Football, handball
and basketball have line-ups (other sports show "This sport has no line-ups."). The sport's side size starts (football 11), the bench
holds at most 12, at most one captain who starts, and the shirt number is copied from the squad (else the roster) when saved, so a
later squad change does not rewrite an announced match.

- A **substitution** (minute 1 to 150) takes a player on the field off and a bench player who has not played on; nobody comes on
  twice, and a player who went off does not return. Football allows five a team.
- **Goals and cards follow the line-up.** Once a team has a line-up, a goal, assist or card linked to a roster player must be by
  someone in it; otherwise saving is refused with the player's name. A team with no line-up, and names typed without a link, are not
  checked. The other way round, a line-up that leaves out a player who already has an event in the match is refused (clearing the
  line-up is allowed).
- **Minutes played are never stored.** They are worked out when the line-up is read, once the match has a result: a starter plays from
  minute 0, a substitute from the minute he came on, until he went off, was sent off (a linked red card) or the match ended. The end is
  the sport's regular length (football 90, handball 60, basketball 40), plus 30 for extra time, pushed out by a later event or
  substitution minute. The public team page's squad adds up minutes and appearances over the finished matches that have a line-up.
- `GET .../lineup` reads both teams; `PUT .../lineup/{teamId}` with `{ version, starters: [{ playerId, captain }], bench, substitutions:
  [{ minute, playerOffId, playerOnId }] }` replaces one team's line-up (empty clears it), before or after the result (`tournament.score`).
  Each change sends `tournament.lineup-changed.v1` and moves the public page's `stamp`.

The Results page has a **Line-up** link on every match whose two teams are known. The line-up page lists each player's role (not picked,
starter or bench), a captain choice, the counts against the sport's limits, the substitutions and, once there is a result, the minutes.
Not looked at in a browser here.
