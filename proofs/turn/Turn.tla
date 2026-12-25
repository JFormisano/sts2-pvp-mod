------------------------------- MODULE Turn -------------------------------
(* The turns of one duel, from the first StartTurn to the last result.    *)
(* Two layers per side, as in the code:                                   *)
(*   ses   NetSession and NetDuelSession: commit, reveal, turn timer      *)
(*   game  DuelBridge and the game's own turn: turn start, the player's   *)
(*         turn, the enemy's turn, playback, waiting for "watched"        *)
(*                                                                        *)
(* Time goes in ticks of 5 seconds. A tick can only pass once everything  *)
(* due has been done, so nothing is late by more than the sizes below.    *)
(*                                                                        *)
(* Left out: what cards do (a play list is a number, and what a turn led  *)
(* to is picked freely, the same for both sides: the engines agree); the  *)
(* state hashes and the exchange of the result; orbs; forged commitments; *)
(* a lost link, a quit or a frozen game (proofs/match has those); a card  *)
(* choice during the start of turn 1, when the timer already runs.        *)
EXTENDS Link, FiniteSets

CONSTANTS
  MaxTurns,      \* the duel is over after this many turns, extra turns and tiebreaker included
  TurnTime,      \* SessionOptions.TurnTime, 120 s
  Grace,         \* SessionOptions.TurnGrace, 15 s
  WatchLimit,    \* DuelBridge.BothWatchedAsync, 45 s
  PlaybackMax,   \* PlaybackView.LongestSeconds, 30 s
  Lead,          \* ChoiceTimeout.Lead, 5 s
  Slow,          \* longest the game takes to start a turn (cards drawn), or to end one the timer ended
  MaxLag,        \* longest a message takes; 0: less than a tick
  WaitWatched,   \* TRUE: protocol 5. FALSE: go on without waiting for "watched", as before it
  HideUntilBoth, \* TRUE: reveal only once the opponent has committed
  AutoEnd,       \* TRUE: the timer ends the turn
  SitterEnds,    \* TRUE: a player who sits out an extra turn hands in nothing at once
  HoldTie        \* TRUE: a tiebreaker waits until a player who sat out has a turn of their own (the fix of bug 87)

VARIABLES link, lag, \* lag: per sender, ticks its oldest message has been on its way
          ses, got, game,
          fate,      \* per turn, what it led to: picked when the first side resolves it
          resolved,  \* per side, the last turn it resolved and with which plays
          called,    \* per side, it has raised OpponentUnresponsive
          gaveUp     \* per side, it went on without "watched"

vars == <<link, lag, ses, got, game, fate, resolved, called, gaveUp>>
Turns == 1..MaxTurns
None == [end |-> "none", takes |-> {}, start |-> "none"]

(* ---- what a turn leads to ---- *)
(* end:   "over"; "draw", so the tiebreaker is next; or "on".             *)
(* takes: who plays the next turn (Ambergris: maybe only one).            *)
(* start: how that turn starts. Poison and the like can end the duel, or  *)
(*        draw it, before anyone plays.                                   *)
Tie(t) == t > 1 /\ (fate[t-1].end = "draw" \/ fate[t-1].start = "draw")
Takes(t) == IF t = 1 \/ Tie(t) THEN Sides ELSE fate[t-1].takes
Fates(t) ==
  {[end |-> "over", takes |-> {}, start |-> "none"]} \cup
  IF t = MaxTurns \/ Tie(t) THEN {}
  ELSE {[end |-> "draw", takes |-> {}, start |-> "none"]} \cup
       [end : {"on"}, takes : (SUBSET Sides) \ {{}}, start : {"on", "over", "draw"}]

(* ---- NetSession ---- n is what one call changes: [ses, link] of side s *)
Send(n, s, m) == [n EXCEPT !.link = LinkSend(@, s, m)]

(* AdvanceTurn, up to the reveal. Resolving is a step of its own because  *)
(* it picks the fate; Tick waits for it.                                  *)
Advance(n, s, g) ==
  IF n.ses.committed /\ ~n.ses.revealed /\ (n.ses.turn \in g.commit \/ ~HideUntilBoth)
  THEN Send([n EXCEPT !.ses.revealed = TRUE], s,
            [type |-> "reveal", turn |-> n.ses.turn, plays |-> n.ses.plays])
  ELSE n

EndTurn(n, s) ==
  Advance(Send([n EXCEPT !.ses.phase = "Waiting", !.ses.committed = TRUE], s,
               [type |-> "commit", turn |-> n.ses.turn, plays |-> 0]), s, got[s])

(* StartTurn, then Charge.                                                *)
StartTurn(n, spent) ==
  [n EXCEPT !.ses = [phase |-> "Planning", turn |-> n.ses.turn + 1, age |-> spent, plays |-> 0,
                     committed |-> FALSE, revealed |-> FALSE, since |-> 0]]

(* NetDuelSession.Continue: BeginTurn or BeginTiebreaker.                 *)
Continue(n, s, spent) ==
  LET f == fate[n.ses.turn] IN
  IF f.end = "on" /\ f.start = "over" THEN [n EXCEPT !.ses.phase = "Over"]
  ELSE IF f.end = "on" /\ f.start = "on" /\ s \notin f.takes /\ SitterEnds THEN EndTurn(StartTurn(n, 0), s)
  ELSE StartTurn(n, spent)

Now(s) == [ses |-> ses[s], link |-> link]
Put(s, n) == ses' = [ses EXCEPT ![s] = n.ses] /\ link' = n.link
At(s, where) == game' = [game EXCEPT ![s] = [at |-> where, w |-> 0, spent |-> 0]]

(* Pump: one message. The wire and the inbox are taken in one step.       *)
Receive(s) ==
  /\ LinkCanArrive(link, Other(s))
  /\ LET l == LinkArrive(link, Other(s))
         m == LinkNext(l, s)
         g == CASE m.type = "commit"  -> [got[s] EXCEPT !.commit = @ \cup {m.turn}]
                [] m.type = "reveal"  -> [got[s] EXCEPT !.reveal = @ \cup {<<m.turn, m.plays>>}]
                [] m.type = "watched" -> [got[s] EXCEPT !.watched = @ \cup {m.turn}]
     IN /\ got' = [got EXCEPT ![s] = g]
        /\ Put(s, Advance([ses |-> ses[s], link |-> LinkTake(l, s)], s, g))
  /\ lag' = [lag EXCEPT ![Other(s)] = 0]
  /\ UNCHANGED <<game, fate, resolved, called, gaveUp>>

(* The end of AdvanceTurn, and NetDuelSession.OnRevealed.                 *)
CanResolve(s) == ses[s].phase = "Waiting" /\ ses[s].revealed /\ \E r \in got[s].reveal : r[1] = ses[s].turn
Resolve(s) ==
  LET t == ses[s].turn
      theirs == (CHOOSE r \in got[s].reveal : r[1] = t)[2]
  IN /\ CanResolve(s)
     /\ \E f \in IF fate[t] = None THEN Fates(t) ELSE {fate[t]} :
          \* Older turns no longer matter; forgetting them keeps the check small.
          /\ fate' = [u \in Turns |-> IF u = t THEN f ELSE IF u = t - 1 THEN fate[u] ELSE None]
          /\ ses' = [ses EXCEPT ![s].phase = IF f.end = "over" THEN "Over" ELSE "Resolved",
                                 ![s].age = 0] \* no timer runs until the next StartTurn
     /\ resolved' = [resolved EXCEPT ![s] =
          [turn |-> t, plays |-> IF s = Host THEN <<ses[s].plays, theirs>> ELSE <<theirs, ses[s].plays>>]]
     /\ UNCHANGED <<link, lag, got, game, called, gaveUp>>

(* Pump: the turn timer.                                                  *)
TimerDue(s) == AutoEnd /\ ses[s].phase = "Planning" /\ ses[s].age >= TurnTime
TimerEnds(s) ==
  /\ TimerDue(s)
  /\ Put(s, EndTurn(Now(s), s))
  /\ UNCHANGED <<lag, got, game, fate, resolved, called, gaveUp>>

(* since: ticks since this side sent its reveal.                          *)
CallDue(s) == /\ ses[s].phase = "Waiting" /\ ~called[s] /\ ses[s].age >= TurnTime + Grace
              /\ (ses[s].revealed => ses[s].since >= Grace)
CallUnresponsive(s) ==
  /\ CallDue(s)
  /\ called' = [called EXCEPT ![s] = TRUE]
  /\ UNCHANGED <<link, lag, ses, got, game, fate, resolved, gaveUp>>

(* ---- the player ---- *)
InTurn(s) == game[s].at = "play" /\ ses[s].phase = "Planning"

PlayCard(s) == \* AddPlay
  /\ InTurn(s) /\ ses[s].plays = 0
  /\ ses' = [ses EXCEPT ![s].plays = 1]
  /\ UNCHANGED <<link, lag, got, game, fate, resolved, called, gaveUp>>

PlayerEnds(s) == \* the game's enemy turn starts, and ResolveTurnAsync calls EndPlanning
  /\ InTurn(s)
  /\ Put(s, EndTurn(Now(s), s)) /\ At(s, "enemy")
  /\ UNCHANGED <<lag, got, fate, resolved, called, gaveUp>>

(* ---- DuelBridge ---- *)
(* BeginTurnAsync, once the game has started its turn. On turn 1, planning *)
(* is already open.                                                       *)
BeginTurn(s) ==
  /\ game[s].at = "starting"
  /\ LET n == IF ses[s].phase = "Resolved" THEN Continue(Now(s), s, game[s].spent) ELSE Now(s)
     IN Put(s, n) /\ At(s, IF n.ses.phase = "Over" THEN "over" ELSE "play")
  /\ UNCHANGED <<lag, got, fate, resolved, called, gaveUp>>

(* Frame: the timer ended planning, so end the game's turn too.           *)
CatchUp(s) ==
  /\ game[s].at = "play" /\ ses[s].phase /= "Planning"
  /\ At(s, "enemy")
  /\ UNCHANGED <<link, lag, ses, got, fate, resolved, called, gaveUp>>

(* ShowResolvedAsync: the result is in.                                   *)
CanShow(s) == game[s].at = "enemy" /\ ses[s].phase \in {"Resolved", "Over"}
Show(s) == CanShow(s) /\ At(s, "playback")
           /\ UNCHANGED <<link, lag, ses, got, fate, resolved, called, gaveUp>>

(* ResolveTurnAsync after ShowResolvedAsync. If the next turn is the      *)
(* opponent's alone, go on inside the enemy's turn; else let the game     *)
(* start our next turn. A tiebreaker that opens as the opponent's turn    *)
(* starts is held (TiebreakerWaiting) until BeginTurn continues again.    *)
GoOn(s, n) ==
  LET f == fate[n.ses.turn] IN
  IF f.end = "on" /\ s \notin f.takes
  THEN IF HoldTie /\ f.start = "draw" THEN Put(s, n) /\ At(s, "starting")
       ELSE Put(s, Continue(n, s, 0)) /\ At(s, "enemy")
  ELSE Put(s, n) /\ At(s, "starting")

(* The turn has been watched or skipped: ReportWatched.                   *)
Watched(s) ==
  /\ game[s].at = "playback"
  /\ LET n == Send(Now(s), s, [type |-> "watched", turn |-> ses[s].turn, plays |-> 0])
     IN IF ses[s].phase = "Over" THEN Put(s, n) /\ At(s, "over")
        ELSE IF WaitWatched /\ ses[s].turn \notin got[s].watched THEN Put(s, n) /\ At(s, "waiting")
        ELSE GoOn(s, n)
  /\ UNCHANGED <<lag, got, fate, resolved, called, gaveUp>>

WaitOver(s) == game[s].at = "waiting" /\ (ses[s].turn \in got[s].watched \/ game[s].w >= WatchLimit)
BothWatched(s) ==
  /\ WaitOver(s)
  /\ gaveUp' = [gaveUp EXCEPT ![s] = @ \/ ses[s].turn \notin got[s].watched]
  /\ GoOn(s, Now(s))
  /\ UNCHANGED <<lag, got, fate, resolved, called>>

(* ---- time ---- *)
(* What a tick does to a screen; empty when the screen cannot last longer.*)
After(s) ==
  LET g == game[s]
      longer == [g EXCEPT !.w = @ + 1]
  IN CASE g.at = "starting" ->
            (IF g.w < Slow THEN {longer} ELSE {}) \cup
            \* a card choice is open: TurnStartClock
            (IF ses[s].phase = "Resolved" /\ g.spent < TurnTime - Lead THEN {[g EXCEPT !.spent = @ + 1]} ELSE {})
       [] g.at = "play" /\ ses[s].phase /= "Planning" -> IF g.w < Slow THEN {longer} ELSE {}
       [] g.at = "playback" -> IF g.w < PlaybackMax THEN {longer} ELSE {}
       [] g.at = "waiting" -> {longer}
       [] OTHER -> {g}

Due(s) == CanResolve(s) \/ TimerDue(s) \/ CallDue(s) \/ CanShow(s) \/ WaitOver(s)
Done == \A s \in Sides : game[s].at = "over"
Min(a, b) == IF a < b THEN a ELSE b

Tick ==
  /\ ~Done
  /\ \A s \in Sides : ~Due(s) /\ (link.wire[s] /= << >> => lag[s] < MaxLag)
  /\ \E a \in After(Host), b \in After(Guest) : game' = <<a, b>>
  /\ lag' = [s \in Sides |-> IF link.wire[s] /= << >> THEN lag[s] + 1 ELSE 0]
  \* The age only matters while the timer runs.
  /\ ses' = [s \in Sides |-> IF ses[s].phase \in {"Planning", "Waiting"}
                             THEN [ses[s] EXCEPT !.age = Min(@ + 1, TurnTime + Grace),
                                                 !.since = IF ses[s].revealed THEN Min(@ + 1, Grace) ELSE 0]
                             ELSE ses[s]]
  /\ UNCHANGED <<link, got, fate, resolved, called, gaveUp>>

Init ==
  /\ link = NewLink /\ lag = <<0, 0>>
  /\ ses = [s \in Sides |-> [phase |-> "Planning", turn |-> 1, age |-> 0, plays |-> 0, committed |-> FALSE, revealed |-> FALSE, since |-> 0]]
  /\ got = [s \in Sides |-> [commit |-> {}, reveal |-> {}, watched |-> {}]]
  /\ game = [s \in Sides |-> [at |-> "starting", w |-> 0, spent |-> 0]]
  /\ fate = [t \in Turns |-> None]
  /\ resolved = [s \in Sides |-> [turn |-> 0, plays |-> <<0, 0>>]]
  /\ called = <<FALSE, FALSE>> /\ gaveUp = <<FALSE, FALSE>>

Player(s) == PlayCard(s) \/ PlayerEnds(s)
Code(s) == \/ Receive(s) \/ Resolve(s) \/ TimerEnds(s) \/ CallUnresponsive(s)
           \/ BeginTurn(s) \/ CatchUp(s) \/ Show(s) \/ Watched(s) \/ BothWatched(s)
Runs == Tick \/ \E s \in Sides : Code(s)
Next == Runs \/ \E s \in Sides : Player(s)
(* Time and the code go on by themselves. A player may never do anything. *)
Spec == Init /\ [][Next]_vars /\ WF_vars(Runs)

(* ---- rules ---- *)
(* A side's plays leave its machine only once the opponent has committed. *)
PlaysHidden == \A s \in Sides :
  LET sent == {link.wire[s][i] : i \in 1..Len(link.wire[s])}
      out == {m.turn : m \in {x \in sent : x.type = "reveal"}} \cup {r[1] : r \in got[Other(s)].reveal}
      o == ses[Other(s)]
  IN \A t \in out : o.turn > t \/ (o.turn = t /\ o.committed)

(* Both sides resolve a turn with the same two lists of plays.            *)
SamePlays == resolved[Host].turn = resolved[Guest].turn => resolved[Host] = resolved[Guest]

(* A side is never more than one turn ahead, and only once the other has  *)
(* handed in its plays. If it waited for "watched", the other has seen    *)
(* that turn's result too.                                                *)
InStep == \A s \in Sides : LET o == Other(s) IN ses[s].turn > ses[o].turn =>
  /\ ses[s].turn = ses[o].turn + 1 /\ ses[o].committed
  /\ WaitWatched /\ ~gaveUp[s] => resolved[o].turn = ses[o].turn

(* Both games run, so nobody is ever called unresponsive.                 *)
NoFalseAlarm == \A s \in Sides : ~called[s]

(* The 45 s limit is never what starts the next turn.                     *)
NobodyGivesUp == \A s \in Sides : ~gaveUp[s]

(* Whoever plays this turn is in a turn of their own while it is open.    *)
EveryoneCanPlay == \A s \in Sides :
  ses[s].phase = "Planning" /\ s \in Takes(ses[s].turn) => game[s].at \in {"starting", "play"}

(* Whoever sits this turn out has handed in at once, so the other player  *)
(* never waits for them.                                                  *)
SitterDone == \A s \in Sides : ses[s].phase = "Planning" => s \in Takes(ses[s].turn)

(* No stuck turn: the duel always gets to its end, on both sides.         *)
Finishes == <>Done
===========================================================================
