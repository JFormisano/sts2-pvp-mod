------------------------------- MODULE Match -------------------------------
(* Who gets which result: a whole match from the start of the run to the  *)
(* result on both sides, with any mix of quits, breaks, crashes, hangs    *)
(* and a failing network.                                                 *)
(*                                                                        *)
(* Describes NetMatchSession (FloorEntered to DeathResult) and the parts  *)
(* of NetSession and NetDuelSession it stands on. Names are those of the  *)
(* C# code. The operators from Leave to Pump take the whole state w and   *)
(* the side s that runs the code, and return the state after the call,    *)
(* because one call or one Tick is one step: a session is single-threaded.*)
(*                                                                        *)
(* Left out, because it cannot change who wins:                           *)
(* - the lobby and the rematch (proofs/lobby): both start in the run;     *)
(* - turn timers, orbs and playback (proofs/turn): a turn ends sometime;  *)
(* - what is played: a turn has one outcome, picked when the second       *)
(*   player ends it, and both games compute the same one (see MayDesync); *)
(* - rewards, HP, gold and the text of a result.                          *)
(* The act 3 tiebreaker is one more turn of the last duel.                *)
EXTENDS Link, FiniteSets, TLC

CONSTANTS
  Acts,         \* the duel of the last act decides the match
  Floors,       \* floors in an act; the last one is the boss
  HasRun,       \* FALSE: no run at all, only the duel (Custom Duel)
  Turns,        \* the most turns in a duel
  Faults,       \* what may go wrong: "quit" "abort" "crash" "hang" "cut"
  MaxFaults,    \* how many of them in one match
  MayDesync,    \* TRUE: the two games may compute different duels
  BadLoadout,   \* TRUE: a Custom Duel loadout breaks the host's limits (both games see it)
  \* Safeguards of the code. TRUE is the code as it is.
  WaitsForOpponent,     \* Call holds the result until the opponent has it too
  TellsBeforeQuitting,  \* Forfeit says "decided" before the goodbye
  TwoGoodbyes,          \* a break says "abandoned", not "closed"
  ClearsActFinished,    \* progress in a new act clears Opponent.ActFinished
  HasTimeout,           \* a silent link is given up
  LooksBeforeReading    \* Pump looks at the connection before it reads, not after (bug 90)

VARIABLES
  p,       \* per side: its NetMatchSession, NetSession and NetDuelSession
  link,
  fate,    \* what the current duel turn comes to, per side; set once both have ended it
  faults   \* what went wrong so far: <<kind, side>>

vars == <<p, link, fate, faults>>

----------------------------------------------------------------------------
(* Who wins: a side, or one of these.                                     *)
Drawn == 0
Nobody == 3
Ongoing == 4

NoResult == [who |-> Ongoing, why |-> "none"]
Result(who, why) == [who |-> who, why |-> why]

Open == [who |-> Ongoing, late |-> FALSE]
(* late: a death by Poison at the next turn start, while the resolved     *)
(* turn is still on screen. A late draw of the last duel is not known yet *)
(* (DecidedOutcome): it goes on to the tiebreaker, so it counts as Open.  *)
Outcomes(act, turn) ==
  (IF turn < Turns THEN {Open} ELSE {}) \cup
  IF act = Acts
  THEN {[who |-> x, late |-> FALSE] : x \in {Drawn, Host, Guest}}
       \cup {[who |-> x, late |-> TRUE] : x \in Sides}
  ELSE {[who |-> Drawn, late |-> l] : l \in BOOLEAN}  \* who wins it changes nothing here

NoDuel == [act |-> 0, turn |-> 0, view |-> "NotStarted",
           local |-> FALSE, remote |-> FALSE,
           committed |-> FALSE, revealed |-> FALSE,
           oppCommit |-> 0, oppReveal |-> 0,
           outs |-> << >>, myResult |-> Ongoing, oppResult |-> Ongoing]

NoOpponent == [act |-> 0, floor |-> 0, finished |-> FALSE, dead |-> FALSE]

NewSide ==
  [phase |-> "InRun", net |-> "Running",
   act |-> 1, floor |-> IF HasRun THEN 0 ELSE Floors,
   cleared |-> FALSE, dead |-> FALSE, nextDuel |-> 1, finishedAct |-> 0,
   opp |-> NoOpponent, duel |-> NoDuel,
   called |-> NoResult, oppCalled |-> FALSE, quitting |-> FALSE,
   result |-> NoResult,
   process |-> "up",    \* "hung", "late" (back, but nothing has arrived from it yet) or "gone"
   threw |-> FALSE]     \* a call in a phase that does not allow it

Init == /\ p = <<NewSide, NewSide>>
        /\ link = NewLink
        /\ fate = <<Open, Open>>
        /\ faults = {}

World == [p |-> p, link |-> link, fate |-> fate]
Become(w) == p' = w.p /\ link' = w.link /\ fate' = w.fate

----------------------------------------------------------------------------
(* NetSession: sending and closing.                                       *)
Send(w, s, m) == [w EXCEPT !.link = LinkSend(@, s, m)]
IsLinkOpen(w, s) == LinkConnected(w.link, s)
Bye(reason) == [t |-> "bye", reason |-> reason]
AbandonedBye == IF TwoGoodbyes THEN "abandoned" ELSE "closed"
Leave(w, s, reason) == [w EXCEPT !.link = LinkClose(LinkSend(@, s, Bye(reason)), s)]
Threw(w, s) == [w EXCEPT !.p[s].threw = TRUE]

(* NetMatchSession: working out the result.                               *)
Over(w, s) == w.p[s].phase = "Over"
Decided(w, s) == Over(w, s) \/ w.p[s].called /= NoResult

(* End and Settle. What the side knew no longer matters: forget it.       *)
End(w, s, r) ==
  IF Over(w, s) THEN w
  ELSE [w EXCEPT !.p[s].phase = "Over", !.p[s].result = r,
                 !.p[s].duel = NoDuel, !.p[s].opp = NoOpponent]

Abandon(w, s, why) == Leave(End(w, s, Result(Nobody, why)), s, AbandonedBye)

Later(a, b) == a.act > b.act \/ (a.act = b.act /\ a.floor > b.floor)
SameSpot(a, b) == a.act = b.act /\ a.floor = b.floor
Passed(death, survivor, clearedIt) ==
  Later(survivor, death) \/ (clearedIt /\ SameSpot(survivor, death))

DeathResult(w, s) ==
  LET me == w.p[s]
      opp == me.opp
      o == Other(s)
      R(x) == Result(x, "RunDeath")
  IN CASE me.dead /\ opp.dead ->
            R(IF Later(me, opp) THEN s ELSE IF Later(opp, me) THEN o ELSE Drawn)
       [] me.dead /\ ~opp.dead /\ Passed(me, opp, opp.finished) -> R(o)
       [] ~me.dead /\ opp.dead /\ Passed(opp, me, me.cleared) -> R(s)
       [] OTHER -> NoResult

(* NetDuelSession.DecidedOutcome, in the duel that decides the match.     *)
FinalDuelResult(w, s) ==
  LET me == w.p[s]
      d == me.duel
  IN IF me.phase /= "Dueling" \/ me.nextDuel /= Acts THEN NoResult
     ELSE IF d.view = "Over" \/ (d.view = "TurnResolved" /\ d.outs[d.turn].late)
     THEN Result(d.outs[d.turn].who, "FinalDuel")
     ELSE NoResult

Worked(w, s) ==
  IF w.p[s].called /= NoResult THEN w.p[s].called
  ELSE IF FinalDuelResult(w, s) /= NoResult THEN FinalDuelResult(w, s)
  ELSE DeathResult(w, s)

OpponentHasResult(w, s) ==
  \/ w.p[s].oppCalled
  \/ w.p[s].nextDuel = Acts /\ w.p[s].duel.oppResult /= Ongoing

Call(w, s, r) ==
  IF Decided(w, s) \/ r = NoResult THEN w
  ELSE LET w1 == Send([w EXCEPT !.p[s].called = r], s, [t |-> "decided"])
       IN IF OpponentHasResult(w1, s) \/ ~WaitsForOpponent THEN End(w1, s, r) ELSE w1

CheckDeathRule(w, s) == Call(w, s, DeathResult(w, s))

OnDisconnected(w, s, reason) ==
  LET worked == Worked(w, s)
      has == OpponentHasResult(w, s)
      quitting == w.p[s].quitting
  IN CASE Over(w, s) -> w
       [] ~Over(w, s) /\ reason = "closed" ->
            IF worked /= NoResult /\ (quitting \/ has) THEN End(w, s, worked)
            ELSE End(w, s, Result(IF quitting THEN Other(s) ELSE s, "Forfeit"))
       [] ~Over(w, s) /\ reason /= "closed" ->
            IF reason = "abandoned" /\ ~has THEN End(w, s, Result(Nobody, "ConnectionLost"))
            ELSE IF worked /= NoResult THEN End(w, s, worked)
            ELSE End(w, s, Result(Nobody, "ConnectionLost"))

(* NetSession.Fail. "silence" is a closed or timed out link.              *)
Fail(w, s, reason) ==
  OnDisconnected([w EXCEPT !.link = LinkClose(@, s), !.p[s].net = "Disconnected"], s, reason)

Desync(w, s) == Abandon([w EXCEPT !.p[s].net = "Desynced"], s, "Desync")

----------------------------------------------------------------------------
(* The duel: NetSession's duel part and NetDuelSession together.          *)

(* NetSession.StartDuelHandshake and NetMatchSession.OnDuelReady.         *)
(* A loadout that breaks the limits ends it there, with no winner.        *)
StartDuelHandshake(w, s, act) ==
  IF BadLoadout THEN Abandon(w, s, "BadLoadout")
  ELSE [w EXCEPT !.p[s].net = "DuelStarting", !.p[s].phase = "DuelStarting",
                 !.p[s].duel = [NoDuel EXCEPT !.act = act]]

BeginTurn(w, s) ==
  [w EXCEPT !.p[s].net = "DuelPlanning", !.p[s].duel.view = "Planning",
            !.p[s].duel.turn = @ + 1,
            !.p[s].duel.committed = FALSE, !.p[s].duel.revealed = FALSE]

CheckDuelStart(w, s) ==
  IF w.p[s].duel.local /\ w.p[s].duel.remote /\ w.p[s].net = "DuelStarting"
  THEN BeginTurn(w, s) ELSE w

(* NetSession.CheckResult and NetMatchSession.OnDuelResult.               *)
CheckResult(w, s) ==
  LET d == w.p[s].duel
      w1 == [w EXCEPT !.p[s].net = "DuelOver"]
  IN IF d.myResult = Ongoing \/ d.oppResult = Ongoing \/ w.p[s].net = "DuelOver" THEN w
     ELSE IF d.myResult /= d.oppResult THEN Desync(w, s)
     ELSE IF d.act = Acts THEN End(w1, s, Result(d.myResult, "FinalDuel"))
     ELSE [w1 EXCEPT !.p[s].nextDuel = d.act + 1, !.p[s].phase = "DuelFinished"]

(* NetDuelSession.Finish, ReportDuelResult and OnFinalDuelResolved.       *)
Finish(w, s) ==
  LET d == w.p[s].duel
      who == d.outs[d.turn].who
      w1 == [w EXCEPT !.p[s].duel.myResult = who]
      w2 == IF IsLinkOpen(w1, s)
            THEN CheckResult(Send(w1, s, [t |-> "result", who |-> who]), s) ELSE w1
      w3 == IF Over(w2, s) THEN w2 ELSE [w2 EXCEPT !.p[s].duel.view = "Over"]
  IN IF d.act = Acts THEN Call(w3, s, FinalDuelResult(w3, s)) ELSE w3

(* NetSession.AdvanceTurn and NetDuelSession.OnRevealed.                  *)
AdvanceTurn(w, s) ==
  LET d == w.p[s].duel
      shows == d.committed /\ ~d.revealed /\ d.oppCommit >= d.turn
      w1 == IF shows
            THEN Send([w EXCEPT !.p[s].duel.revealed = TRUE], s, [t |-> "reveal", turn |-> d.turn])
            ELSE w
      out == w.fate[s]
      w2 == Send([w1 EXCEPT !.p[s].net = "DuelResolving", !.p[s].duel.view = "TurnResolved",
                            !.p[s].duel.outs = Append(@, out)],
                 s, [t |-> "hash", turn |-> d.turn, out |-> out])
  IN IF d.committed /\ (d.revealed \/ shows) /\ d.oppReveal >= d.turn /\ w.p[s].net = "DuelWaitingForOpponent"
     THEN IF out.who /= Ongoing /\ ~out.late THEN Finish(w2, s) ELSE w2
     ELSE w1

----------------------------------------------------------------------------
(* NetSession.Handle, with the match's answer to each event.              *)
Handle(w, s, m) ==
  LET me == w.p[s] IN
  CASE m.t = "bye" -> Fail(w, s, m.reason)
    [] m.t = "progress" ->
         CheckDeathRule([w EXCEPT !.p[s].opp =
           [act |-> m.act, floor |-> m.floor, dead |-> @.dead,
            finished |-> @.finished /\ (m.act = @.act \/ ~ClearsActFinished)]], s)
    [] m.t = "actFinished" ->
         LET w1 == CheckDeathRule([w EXCEPT !.p[s].opp =
                     [act |-> m.act, floor |-> m.floor, dead |-> @.dead, finished |-> TRUE]], s)
         IN IF me.finishedAct = m.act /\ w1.p[s].net = "WaitingForOpponentAct" /\ ~Over(w1, s)
            THEN StartDuelHandshake(w1, s, m.act) ELSE w1
    [] m.t = "died" ->
         CheckDeathRule([w EXCEPT !.p[s].opp =
           [act |-> m.act, floor |-> m.floor, dead |-> TRUE, finished |-> FALSE]], s)
    [] m.t = "duelStart" ->
         IF m.act /= me.duel.act THEN Desync(w, s)
         ELSE CheckDuelStart([w EXCEPT !.p[s].duel.remote = TRUE], s)
    [] m.t = "commit" -> AdvanceTurn([w EXCEPT !.p[s].duel.oppCommit = m.turn], s)
    [] m.t = "reveal" -> AdvanceTurn([w EXCEPT !.p[s].duel.oppReveal = m.turn], s)
    [] m.t = "hash" ->
         \* Ours is always in first: the opponent's plays came before their hash.
         IF m.turn > Len(me.duel.outs) THEN Threw(w, s)
         ELSE IF me.duel.outs[m.turn] /= m.out THEN Desync(w, s) ELSE w
    [] m.t = "result" -> CheckResult([w EXCEPT !.p[s].duel.oppResult = m.who], s)
    [] m.t = "decided" ->
         LET w1 == [w EXCEPT !.p[s].oppCalled = TRUE]
         IN IF me.called /= NoResult THEN End(w1, s, me.called) ELSE w1

RECURSIVE ReadAll(_, _)
ReadAll(w, s) ==
  IF Over(w, s) \/ ~LinkCanRead(w.link, s) THEN w
  ELSE ReadAll(Handle([w EXCEPT !.link = LinkTake(@, s)], s, LinkNext(w.link, s)), s)

(* NetSession.Pump: every frame first, then the state of the connection.  *)
Pump(w, s) ==
  LET w1 == ReadAll(w, s)
  IN IF ~Over(w1, s) /\ ~IsLinkOpen(w1, s) THEN Fail(w1, s, "silence") ELSE w1

NoticeClosedLink(w, s) == IF IsLinkOpen(w, s) THEN w ELSE Pump(w, s)

----------------------------------------------------------------------------
(* What the two games do.                                                 *)
Up(s) == p[s].process \in {"up", "late"}
Playing(s) == Up(s) /\ p[s].phase /= "Over"

(* Each "Can" says when a step is possible; NobodyIsStuck uses them.      *)
CanTick(s) == Playing(s) /\ (LinkCanRead(link, s) \/ ~IsLinkOpen(World, s))
Tick(s) ==
  /\ CanTick(s)
  /\ Become(Pump(World, s))
  /\ UNCHANGED faults

(* TcpTransport reads on its own thread, so the opponent's last frames    *)
(* and the close can come while Pump runs. It has seen an open connection *)
(* before it read, so it reads the frames, and only the next Tick reports *)
(* the close. When it looked after reading, a close that came right after *)
(* its last look at the inbox left those frames unread (bug 90).          *)
(* Frames that come too late for this Tick are an Arrive after it.        *)
TickDuringClose(s) ==
  /\ Playing(s)
  /\ ~link.open[Other(s)] /\ LinkCanArrive(link, Other(s))
  /\ LET late == link.wire[Other(s)]
     IN IF LooksBeforeReading
        THEN Become(ReadAll([World EXCEPT !.link.wire[Other(s)] = << >>, !.link.inbox[s] = @ \o late], s))
        ELSE LET w1 == ReadAll(World, s)
             IN /\ ~Over(w1, s)
                /\ Become(Fail([w1 EXCEPT !.link.wire[Other(s)] = << >>], s, "silence"))
  /\ UNCHANGED faults

(* The run. The game calls these only while the match is undecided.       *)
InRun(s) == Playing(s) /\ p[s].phase = "InRun" /\ p[s].called = NoResult

CanEnterFloor(s) == HasRun /\ InRun(s) /\ (p[s].cleared \/ p[s].floor < Floors)
FloorEntered(s) ==
  /\ CanEnterFloor(s)
  /\ LET w == NoticeClosedLink(World, s)
         to == IF p[s].cleared THEN [act |-> p[s].act + 1, floor |-> 1]
               ELSE [act |-> p[s].act, floor |-> p[s].floor + 1]
         w1 == Send([w EXCEPT !.p[s].act = to.act, !.p[s].floor = to.floor, !.p[s].cleared = FALSE],
                    s, [t |-> "progress", act |-> to.act, floor |-> to.floor])
     IN Become(IF Decided(w, s) THEN w
               ELSE IF w.p[s].phase /= "InRun" THEN Threw(w, s)
               ELSE IF IsLinkOpen(w1, s) THEN CheckDeathRule(w1, s) ELSE w1)
  /\ UNCHANGED faults

CanBeatBoss(s) == InRun(s) /\ p[s].floor = Floors /\ ~p[s].cleared
BossDefeated(s) ==
  /\ CanBeatBoss(s)
  /\ LET w == NoticeClosedLink(World, s)
         act == p[s].act
         w1 == [w EXCEPT !.p[s].cleared = TRUE]
         \* NetSession.FinishAct
         sent == Send([w1 EXCEPT !.p[s].finishedAct = act, !.p[s].phase = "WaitingAtBoss",
                                 !.p[s].net = "WaitingForOpponentAct"],
                      s, [t |-> "actFinished", act |-> act, floor |-> Floors])
         opp == w.p[s].opp
     IN Become(IF Decided(w, s) THEN w
               ELSE IF w.p[s].phase /= "InRun" \/ act /= w.p[s].nextDuel \/ w.p[s].net /= "Running" THEN Threw(w, s)
               ELSE IF opp.dead
               THEN IF IsLinkOpen(w1, s) /\ Passed(opp, w1.p[s], TRUE)
                    THEN CheckDeathRule(sent, s)
                    ELSE Send([w1 EXCEPT !.p[s].nextDuel = @ + 1], s,
                              [t |-> "progress", act |-> act, floor |-> Floors])
               ELSE IF opp.finished /\ opp.act = act THEN StartDuelHandshake(sent, s, act)
               ELSE sent)
  /\ UNCHANGED faults

PlayerDied(s) ==
  /\ HasRun /\ InRun(s) /\ p[s].floor > 0 /\ ~p[s].cleared
  /\ LET w == NoticeClosedLink(World, s)
         w1 == Send([w EXCEPT !.p[s].dead = TRUE, !.p[s].phase = "Spectating"],
                    s, [t |-> "died", act |-> p[s].act, floor |-> p[s].floor])
     IN Become(IF Decided(w, s) THEN w
               ELSE IF w.p[s].phase /= "InRun" THEN Threw(w, s)
               ELSE IF IsLinkOpen(w1, s) THEN CheckDeathRule(w1, s) ELSE w1)
  /\ UNCHANGED faults

(* The duel.                                                              *)
CanStartDuel(s) == Playing(s) /\ p[s].phase = "DuelStarting"
StartDuel(s) ==
  /\ CanStartDuel(s)
  /\ Become(CheckDuelStart(Send([World EXCEPT !.p[s].phase = "Dueling", !.p[s].duel.local = TRUE],
                                s, [t |-> "duelStart", act |-> p[s].duel.act]), s))
  /\ UNCHANGED faults

(* The player who ends the turn last settles what it comes to.            *)
CanEndTurn(s) == Playing(s) /\ p[s].net = "DuelPlanning"
EndTurn(s) ==
  /\ CanEndTurn(s)
  /\ LET d == p[s].duel
         other == p[Other(s)].duel
         w == Send([World EXCEPT !.p[s].duel.committed = TRUE, !.p[s].duel.view = "WaitingForOpponent",
                                 !.p[s].net = "DuelWaitingForOpponent"],
                   s, [t |-> "commit", turn |-> d.turn])
     IN IF other.act = d.act /\ other.turn = d.turn /\ other.committed
        THEN \E a, b \in Outcomes(d.act, d.turn) :
               /\ MayDesync \/ a = b
               /\ Become(AdvanceTurn([w EXCEPT !.fate = <<a, b>>], s))
        ELSE Become(AdvanceTurn(w, s))
  /\ UNCHANGED faults

(* NetDuelSession.Continue: the resolved turn leaves the screen.          *)
CanDuelContinue(s) == Playing(s) /\ p[s].phase = "Dueling" /\ p[s].duel.view = "TurnResolved"
DuelContinue(s) ==
  /\ CanDuelContinue(s)
  /\ Become(IF p[s].duel.outs[p[s].duel.turn].late THEN Finish(World, s) ELSE BeginTurn(World, s))
  /\ UNCHANGED faults

(* NetMatchSession.Continue: the result of the duel leaves the screen.    *)
CanContinue(s) == Playing(s) /\ p[s].phase = "DuelFinished" /\ p[s].called = NoResult
Continue(s) ==
  /\ CanContinue(s)
  /\ Become(CheckDeathRule([World EXCEPT !.p[s].phase = "InRun", !.p[s].net = "Running",
                                         !.p[s].duel = NoDuel], s))
  /\ UNCHANGED faults

(* Dispose once the match is over: the player leaves the result screen.   *)
LeaveResult(s) ==
  /\ Up(s) /\ p[s].phase = "Over" /\ link.open[s]
  /\ Become(Leave(World, s, IF p[s].result.who = Nobody THEN AbandonedBye ELSE "closed"))
  /\ UNCHANGED faults

----------------------------------------------------------------------------
(* What can go wrong.                                                     *)
May(kind, s) ==
  /\ kind \in Faults /\ Cardinality(faults) < MaxFaults
  /\ <<kind, s>> \notin faults
  /\ faults' = faults \cup {<<kind, s>>}

Forfeit(s) ==
  /\ Playing(s) /\ May("quit", s)
  /\ LET w == NoticeClosedLink([World EXCEPT !.p[s].quitting = TRUE], s)
         worked == Worked(w, s)
         told == IF TellsBeforeQuitting THEN Send(w, s, [t |-> "decided"]) ELSE w
     IN Become(IF Over(w, s) THEN w
               ELSE IF worked /= NoResult THEN End(Leave(told, s, "closed"), s, worked)
               ELSE End(Leave(w, s, "closed"), s, Result(Other(s), "Forfeit")))

Abort(s) ==
  /\ Playing(s) /\ May("abort", s)
  /\ LET w == NoticeClosedLink(World, s)
         r == IF w.p[s].called /= NoResult \/ OpponentHasResult(w, s) THEN Worked(w, s) ELSE NoResult
     IN Become(IF Over(w, s) THEN w
               ELSE IF r /= NoResult THEN End(Leave(Send(w, s, [t |-> "decided"]), s, AbandonedBye), s, r)
               ELSE Abandon(w, s, "Error"))

(* The process dies; its system closes the connection. With "cut" as      *)
(* well, the whole computer goes.                                         *)
Crash(s) ==
  /\ Up(s) /\ link.open[s] /\ May("crash", s)
  /\ p' = [p EXCEPT ![s].process = "gone"]
  /\ link' = LinkClose(link, s)
  /\ UNCHANGED fate

Hang(s) ==
  /\ Playing(s) /\ May("hang", s)
  /\ p' = [p EXCEPT ![s].process = "hung"]
  /\ UNCHANGED <<link, fate>>
Resume(s) ==
  /\ p[s].process = "hung"
  /\ p' = [p EXCEPT ![s].process = "late"]
  /\ UNCHANGED <<link, fate, faults>>

Cut == /\ ~link.cut /\ May("cut", Host)
       /\ link' = LinkCut(link)
       /\ UNCHANGED <<p, fate>>

(* 20 s with nothing from the opponent. After a hang this can still       *)
(* happen while their first frames are on the way.                        *)
Silent(s) ==
  /\ HasTimeout /\ Playing(s) /\ ~LinkCanRead(link, s) /\ IsLinkOpen(World, s)
  /\ link.cut \/ (p[Other(s)].process = "hung" /\ ~LinkCanArrive(link, Other(s)))
TimeOut(s) ==
  /\ \/ Silent(s)
     \/ HasTimeout /\ Playing(s) /\ ~LinkCanRead(link, s) /\ IsLinkOpen(World, s) /\ p[Other(s)].process = "late"
  /\ Become(Fail(World, s, "silence"))
  /\ UNCHANGED faults

(* A frame arrives; "ping" is one the model does not carry.               *)
Heard(s) == IF p[s].process = "late" THEN [p EXCEPT ![s].process = "up"] ELSE p
Arrive(s) ==
  /\ LinkCanArrive(link, s)
  /\ link' = LinkArrive(link, s)
  /\ p' = Heard(s)
  /\ UNCHANGED <<fate, faults>>
PingArrives(s) ==
  /\ p[s].process = "late" /\ ~LinkCanArrive(link, s) /\ ~link.cut
  /\ p' = Heard(s)
  /\ UNCHANGED <<link, fate, faults>>

----------------------------------------------------------------------------
Next == Cut \/ \E s \in Sides :
  \/ FloorEntered(s) \/ BossDefeated(s) \/ PlayerDied(s) \/ StartDuel(s)
  \/ EndTurn(s) \/ DuelContinue(s) \/ Continue(s)
  \/ Tick(s) \/ TickDuringClose(s) \/ LeaveResult(s)
  \/ Forfeit(s) \/ Abort(s) \/ Crash(s) \/ Hang(s) \/ Resume(s)
  \/ TimeOut(s) \/ Arrive(s) \/ PingArrives(s)

Spec == Init /\ [][Next]_vars

----------------------------------------------------------------------------
(* The rules.                                                             *)
R(s) == p[s].result
HasWinnerOrDraw(s) == R(s).who \in {Drawn, Host, Guest}
Did(kind, s) == <<kind, s>> \in faults
Happened(kinds) == \E f \in faults : f[1] \in kinds

(* Both games never show their own player a win.                          *)
NeverTwoWinners == ~(R(Host).who = Host /\ R(Guest).who = Guest)

(* Two different results only when a player who quit holds a loss for it.  *)
OnlyAQuitExplainsADifference ==
  (HasWinnerOrDraw(Host) /\ HasWinnerOrDraw(Guest) /\ R(Host).who /= R(Guest).who)
    => \E s \in Sides : Did("quit", s) /\ R(s) = Result(Other(s), "Forfeit")

(* With a working link both sides end the same, "no result" included,     *)
(* unless both quit or broke at the same moment.                          *)
SameOnAWorkingLink ==
  (R(Host).who /= Ongoing /\ R(Guest).who /= Ongoing /\ ~Happened({"cut", "crash", "hang"})
     /\ ~(\A s \in Sides : Did("quit", s) \/ Did("abort", s)))
    => R(Host).who = R(Guest).who

(* As SameOnAWorkingLink, for matches nothing went wrong in.             *)
SameWhenNothingGoesWrong ==
  (R(Host).who /= Ongoing /\ R(Guest).who /= Ongoing /\ faults = {})
    => R(Host).who = R(Guest).who

(* A result is what really happened in the two games, not just what the   *)
(* messages said.                                                         *)
ResultIsTrue == \A s \in Sides :
  LET x == R(s).who
      l == Other(x)
  IN CASE R(s).why = "Forfeit" -> x \in Sides /\ Did("quit", l)
       [] R(s).why = "FinalDuel" -> x = fate[s].who
       [] R(s).why = "RunDeath" ->
            IF x = Drawn THEN p[Host].dead /\ p[Guest].dead /\ SameSpot(p[Host], p[Guest])
            ELSE p[l].dead /\ Passed(p[l], p[x], p[x].cleared)
       [] OTHER -> TRUE

(* A player who quit wins only if they had already won.                   *)
QuittingNeverWins == \A s \in Sides :
  (Did("quit", s) /\ R(s).who = s) => R(s).why \in {"FinalDuel", "RunDeath"}

(* "No result" needs a broken game, link or loadout. Quitting alone never *)
(* gives it.                                                             *)
NoResultHasACause ==
  (\E s \in Sides : R(s).who = Nobody) => MayDesync \/ BadLoadout \/ Happened({"abort", "crash", "hang", "cut"})

(* A result once worked out stays, unless the opponent quit or broke      *)
(* before having it.                                                      *)
AResultIsKept == \A s \in Sides :
  (p[s].called /= NoResult /\ R(s) /= NoResult /\ R(s) /= p[s].called) =>
    \/ Did("quit", Other(s)) /\ R(s) = Result(s, "Forfeit")
    \/ Did("abort", Other(s)) /\ R(s).who = Nobody
    \/ MayDesync

(* Two games that computed different duels never name a winner. Holds     *)
(* when nothing else goes wrong; with a cut both can win (known limit c). *)
ADesyncIsNoResult ==
  fate[Host] /= fate[Guest] => \A s \in Sides : R(s).who \in {Nobody, Ongoing}

(* A duel starts only once both have beaten that act's boss, for the same *)
(* act on both sides, and the two games never disagree by themselves.     *)
InDuel(s) == p[s].phase \in {"DuelStarting", "Dueling"}
SameDuel ==
  /\ \A s \in Sides : InDuel(s) =>
       /\ p[Other(s)].finishedAct >= p[s].duel.act /\ p[s].finishedAct = p[s].duel.act
       /\ InDuel(Other(s)) => p[Other(s)].duel.act = p[s].duel.act
  /\ MayDesync \/ \A s \in Sides : R(s).why /= "Desync"

(* A loadout that breaks the limits never gets as far as a duel.          *)
ABadLoadoutNeverDuels ==
  BadLoadout => \A s \in Sides : ~InDuel(s) /\ R(s).why /= "FinalDuel"

(* No call comes in a phase that would make it throw.                     *)
NothingThrows == \A s \in Sides : ~p[s].threw

(* Nobody is stuck at a boss, spectating, in a duel or after it. Written  *)
(* as two rules, which TLC checks far faster than one with fairness:      *)
(* - every match comes to rest, whatever happens in it;                   *)
(* - at rest, everybody whose game still runs has their result. At rest   *)
(*   means that nobody can play on, no game has anything to read, nothing *)
(*   is on its way, and nobody is waiting for a silent link to time out.  *)
(* So a player only ever waits for the other player to play on.           *)
EveryMatchComesToRest == <>[][FALSE]_vars
AtRest == \A s \in Sides :
  ~(CanEnterFloor(s) \/ CanBeatBoss(s) \/ CanStartDuel(s) \/ CanEndTurn(s) \/ CanDuelContinue(s)
    \/ CanContinue(s) \/ CanTick(s) \/ LinkCanArrive(link, s) \/ Silent(s))
NobodyIsStuck == AtRest => \A s \in Sides :
  p[s].phase = "Over" \/ p[s].process \in {"hung", "gone"}

(* Not promised; see the .fails.cfg files of the known limits.            *)
BothHearTheResult ==
  (R(Host).who /= Ongoing /\ R(Guest).who /= Ongoing) => R(Host).who = R(Guest).who
ACrashIsALoss == \A s \in Sides : (p[s].process = "gone" /\ R(Other(s)).who /= Ongoing)
  => R(Other(s)).who = Other(s)
=============================================================================
