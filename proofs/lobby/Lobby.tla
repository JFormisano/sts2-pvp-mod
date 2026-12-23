------------------------------- MODULE Lobby -------------------------------
(* The lobby and Rematch: from the moment there is a link until both games *)
(* start their run, again and again over the same link.                    *)
(* It follows NetSession.cs (lobby, Handle, ReleaseForRematch),            *)
(* NetMatchSession.cs (Ready, Unready, TakeRematchLink, Dispose) and       *)
(* MatchFlow.cs (ConnectAsync, CancelLobby, LeaveAsync, RematchAsync).     *)
(*                                                                         *)
(* Left out:                                                               *)
(* - The match itself. A side decides the result once, may send one more   *)
(*   frame about the match (it stands for every other message of it), and  *)
(*   is on the result screen once both have decided. See proofs/match.     *)
(* - Different builds. Both players have the same, so nobody is refused.   *)
(* - Pings. A cut link is noticed in the end, and a working one is never   *)
(*   taken for a cut one. That needs a game that never hangs for 20 s.     *)
(* - How long things take. "In the end" has no time limit here.            *)
(*                                                                         *)
(* Looser than the code: Pump reads every frame that is there in one go;   *)
(* here a player may act between two of them.                              *)
(*                                                                         *)
(* Custom Duel's rules are two values, "a" and "b". The host changes them   *)
(* (NetSession.SetRules); welcome and "rules" carry them with a revision    *)
(* number, and a Ready names the revision its sender had seen.              *)
EXTENDS Link, FiniteSets

CONSTANTS Characters,
          Matches,     \* matches over one link: 1 is no rematch
          MaxPicks,    \* character changes of each player, in each lobby
          MaxUnready,  \* times each player takes Ready back, in each lobby
          MaxChanges,  \* rule changes by the host, in each lobby
          MayCut,      \* TRUE: the network may fail
          MayCrash,    \* TRUE: a game may vanish without a goodbye
          Without      \* safeguards of the code that are switched off:
\* "greet waits"    a guest says hello in a rematch only once the host has asked too
\* "old dropped"    until the opponent asks too, what they send is dropped
\* "asked is kept"  the new session is told that the opponent has already asked
\* "start picks"    the host's start message carries both characters
\* "closed is read" a link that closed before the session was made is still read and reported (bug 89)
\* "change unticks host"   a rule change clears the guest's Ready on the host
\* "change unticks guest"  a guest who receives new rules is no longer ready
\* "ready names rules"     the host ignores a Ready for an older revision

VARIABLES link,
          p,           \* per side, what its game knows. See NewSession
          began,       \* per side, the last match it started
          oldActed,    \* a message of another match was acted on
          unseen,      \* a match started on rules the guest had not readied for
          refused      \* the host turned the guest away

vars == <<link, p, began, oldActed, unseen, refused>>

Has(safeguard) == safeguard \notin Without

(* at:                                                                     *)
(*   Connecting  the link is up, ConnectAsync has not made a session yet   *)
(*   Lobby, InRun                                                          *)
(*   Result      the result screen, with Rematch                           *)
(*   Between     Rematch pressed, leaving the old run (RematchAsync)       *)
(*   Gone        this player left, or has been told that the link is over  *)
(* deaf: the session was born Disconnected, so its Pump does nothing.      *)
NewSession(char, match) ==
  [at |-> "Lobby", match |-> match, deaf |-> FALSE, me |-> char, opp |-> "",
   seed |-> 0, awaiting |-> FALSE, helloSent |-> FALSE, handshake |-> FALSE,
   ready |-> FALSE, oppReady |-> FALSE, wants |-> FALSE,
   decided |-> FALSE, oppDecided |-> FALSE, sentLate |-> FALSE,
   picks |-> 0, unreadies |-> 0,
   rules |-> "a", rev |-> 0, changes |-> 0,
   agreed |-> 0]  \* not in the code: the revision this player last readied for

NotBegan == [match |-> 0, seed |-> 0, host |-> "", guest |-> "", rules |-> ""]

(* A player who is gone. What their game still knew, and what is still on  *)
(* its way to them, changes nothing any more, so it is cleared: that keeps *)
(* the number of states down.                                              *)
Gone == [NewSession("", 0) EXCEPT !.at = "Gone"]
Close(l, s) == [LinkClose(l, s) EXCEPT !.inbox[s] = << >>, !.wire[Other(s)] = << >>]

Init ==
  /\ link = NewLink
  /\ p \in [Sides -> {[NewSession(c, 1) EXCEPT !.at = "Connecting"] : c \in Characters}]
  /\ began = <<NotBegan, NotBegan>>
  /\ oldActed = FALSE
  /\ unseen = FALSE
  /\ refused = FALSE

(* Every frame carries the number of its match. The code has no such number: *)
(* it is only here to notice when a frame acts on another match.             *)
Msg(s, type) == [type |-> type, match |-> p[s].match]

(* The host's seed is new for each match, so the number stands for it.     *)
(* The mode (full match or custom duel) is fixed for a session and travels *)
(* in the same welcome, so what holds for the seed holds for the mode.     *)
Seed(match) == match

----------------------------------------------------------------------------
(* Starting a session                                                      *)

(* NetSession.Greet, as the change to the state q and the frames to send.  *)
Greeting(s, q) ==
  IF s = Guest /\ ~q.helloSent
  THEN <<[type |-> "hello", match |-> q.match, char |-> q.me]>> ELSE << >>

RECURSIVE SendAll(_, _, _)
SendAll(l, s, ms) == IF ms = << >> THEN l ELSE SendAll(LinkSend(l, s, Head(ms)), s, Tail(ms))

(* The NetSession constructor and Start, on a new link.                    *)
Open(s) ==
  /\ p[s].at = "Connecting"
  /\ LET q == [p[s] EXCEPT !.at = "Lobby",
                           !.deaf = ~LinkConnected(link, s) /\ ~Has("closed is read"),
                           !.seed = IF s = Host THEN Seed(1) ELSE 0]
     IN /\ p' = [p EXCEPT ![s] = [q EXCEPT !.helloSent = TRUE]]
        /\ link' = SendAll(link, s, Greeting(s, q))
  /\ UNCHANGED <<began, oldActed, unseen, refused>>

(* MatchFlow.RematchAsync, first line: TakeRematchLink. With the link      *)
(* closed it gives nothing, and the player goes to the main menu.          *)
PressRematch(s) ==
  /\ p[s].at = "Result"
  /\ p[s].match < Matches
  /\ IF LinkConnected(link, s)
     THEN p' = [p EXCEPT ![s].at = "Between"] /\ UNCHANGED link
     ELSE p' = [p EXCEPT ![s] = Gone] /\ link' = Close(link, s)
  /\ UNCHANGED <<began, oldActed, unseen, refused>>

(* The rest of RematchAsync: the run is left, and a new session takes over *)
(* the link. It says so, and greets if the opponent has already asked.     *)
OpenRematch(s) ==
  /\ p[s].at = "Between"
  /\ LET asked == p[s].wants /\ Has("asked is kept")
         new == [NewSession(p[s].me, p[s].match + 1) EXCEPT !.rules = IF s = Host THEN p[s].rules ELSE "a"]
         q == [new EXCEPT !.awaiting = ~asked,
                          !.deaf = ~LinkConnected(link, s) /\ ~Has("closed is read"),
                          !.seed = IF s = Host THEN Seed(new.match) ELSE 0]
         greets == asked \/ ~Has("greet waits")
         ask == <<[type |-> "rematch", match |-> q.match]>>
     IN /\ p' = [p EXCEPT ![s] = [q EXCEPT !.helloSent = greets]]
        /\ link' = SendAll(link, s, IF greets THEN ask \o Greeting(s, q) ELSE ask)
  /\ UNCHANGED <<began, oldActed, unseen, refused>>

----------------------------------------------------------------------------
(* What a player does                                                      *)

(* NetSession.SetCharacter.                                                *)
Pick(s, c) ==
  /\ p[s].at = "Lobby" /\ ~p[s].ready
  /\ c /= p[s].me
  /\ p[s].picks < MaxPicks
  /\ p' = [p EXCEPT ![s].me = c, ![s].picks = @ + 1]
  /\ link' = IF (IF s = Host THEN p[s].handshake ELSE p[s].helloSent)
             THEN LinkSend(link, s, [type |-> "pick", match |-> p[s].match, char |-> c])
             ELSE link
  /\ UNCHANGED <<began, oldActed, unseen, refused>>

(* NetSession.TryStartMatch, for the host's state q after a change to it.  *)
Starts(s, q) == s = Host /\ q.at = "Lobby" /\ q.ready /\ q.oppReady
Started(q) == [match |-> q.match, seed |-> q.seed, host |-> q.me, guest |-> q.opp, rules |-> q.rules]

(* Changes the state of s to q, sends ms, and starts the match if q says so. *)
Become(l, s, q, ms) ==
  IF Starts(s, q)
  THEN /\ p' = [p EXCEPT ![s] = [q EXCEPT !.at = "InRun"]]
       /\ link' = SendAll(l, s, Append(ms, [type |-> "start", match |-> q.match, host |-> q.me, guest |-> q.opp]))
       /\ began' = [began EXCEPT ![s] = Started(q)]
       /\ unseen' = (unseen \/ (p[Guest].at /= "Gone" /\ p[Guest].agreed /= q.rev))  \* a guest who has left is forgotten
  ELSE /\ p' = [p EXCEPT ![s] = q]
       /\ link' = SendAll(l, s, ms)
       /\ UNCHANGED <<began, unseen>>

ReadyMsg(s, ready) == [type |-> "ready", match |-> p[s].match, ready |-> ready, rev |-> p[s].rev]

(* NetMatchSession.Ready.                                                  *)
Ready(s) ==
  /\ p[s].at = "Lobby" /\ p[s].handshake /\ ~p[s].ready
  /\ Become(link, s, [p[s] EXCEPT !.ready = TRUE, !.agreed = p[s].rev], <<ReadyMsg(s, TRUE)>>)
  /\ UNCHANGED <<oldActed, refused>>

(* NetMatchSession.Unready.                                                *)
Unready(s) ==
  /\ p[s].at = "Lobby" /\ p[s].ready /\ ~p[s].oppReady
  /\ p[s].unreadies < MaxUnready
  /\ Become(link, s, [p[s] EXCEPT !.ready = FALSE, !.unreadies = @ + 1], <<ReadyMsg(s, FALSE)>>)
  /\ UNCHANGED <<oldActed, refused>>

(* NetSession.SetRules, from the host's lobby panel. With the same rules it *)
(* does nothing, so a change always means the other value.                  *)
SetRules ==
  /\ p[Host].at = "Lobby" /\ p[Host].changes < MaxChanges
  /\ LET q == [p[Host] EXCEPT !.rules = IF @ = "a" THEN "b" ELSE "a",
                              !.rev = @ + 1, !.changes = @ + 1,
                              !.oppReady = IF Has("change unticks host") THEN FALSE ELSE @]
     IN /\ p' = [p EXCEPT ![Host] = q]
        /\ link' = IF q.handshake
                   THEN LinkSend(link, Host, [type |-> "rules", match |-> q.match, rules |-> q.rules, rev |-> q.rev])
                   ELSE link
  /\ UNCHANGED <<began, oldActed, unseen, refused>>

(* Cancel, Back, Main menu, or quitting the run: a goodbye, then the link  *)
(* is closed. Without a session (ConnectAsync cancelled, or leaving the    *)
(* old run failed) there is no goodbye.                                    *)
Leave(s) ==
  /\ p[s].at /= "Gone"
  /\ p' = [p EXCEPT ![s] = Gone]
  /\ link' = Close(IF p[s].at \in {"Connecting", "Between"} THEN link
                   ELSE LinkSend(link, s, Msg(s, "bye")), s)
  /\ UNCHANGED <<began, oldActed, unseen, refused>>

(* The game vanishes.                                                      *)
Crash(s) ==
  /\ MayCrash /\ p[s].at /= "Gone"
  /\ p' = [p EXCEPT ![s] = Gone]
  /\ link' = Close(link, s)
  /\ UNCHANGED <<began, oldActed, unseen, refused>>

----------------------------------------------------------------------------
(* The match, as little of it as Rematch needs                             *)

ShowResult(q) == IF q.at = "InRun" /\ q.decided /\ q.oppDecided THEN [q EXCEPT !.at = "Result"] ELSE q

(* NetMatchSession.Call: this side has worked out who won.                 *)
Decide(s) ==
  /\ p[s].at = "InRun" /\ ~p[s].decided
  /\ p' = [p EXCEPT ![s] = ShowResult([@ EXCEPT !.decided = TRUE])]
  /\ link' = LinkSend(link, s, Msg(s, "decided"))
  /\ UNCHANGED <<began, oldActed, unseen, refused>>

(* Any other message about the match, up to the moment the link is given   *)
(* to the next one.                                                        *)
SendLate(s) ==
  /\ p[s].at \in {"InRun", "Result"} /\ ~p[s].sentLate
  /\ p' = [p EXCEPT ![s].sentLate = TRUE]
  /\ link' = LinkSend(link, s, Msg(s, "about the match"))
  /\ UNCHANGED <<began, oldActed, unseen, refused>>

----------------------------------------------------------------------------
(* NetSession.Pump                                                         *)

Pumps(s) == p[s].at \in {"Lobby", "InRun", "Result"} /\ ~p[s].deaf

Fail(s, l) == p' = [p EXCEPT ![s] = Gone] /\ link' = Close(l, s) /\ UNCHANGED <<began, unseen>>

Ignore(s, l) == link' = l /\ UNCHANGED <<p, began, unseen>>

(* NetSession.Handle for one frame. A frame acts on the session only in    *)
(* the branches that change p, and then it has to be of the same match.    *)
Read(s) ==
  /\ Pumps(s) /\ LinkCanRead(link, s)
  /\ LET m == LinkNext(link, s)
         l == LinkTake(link, s)
         q == p[s]
         lobby == q.at = "Lobby"
         dropped == q.awaiting /\ Has("old dropped") /\ m.type \notin {"rematch", "bye"}
         acts == /\ ~dropped
                 /\ CASE m.type = "hello" -> s = Host
                      [] m.type = "welcome" -> s = Guest
                      [] m.type = "pick" -> q.handshake /\ lobby
                      [] m.type = "ready" -> lobby
                      [] m.type = "start" -> s = Guest /\ q.handshake /\ lobby
                      [] m.type = "rules" -> s = Guest /\ q.handshake /\ lobby
                      [] OTHER -> TRUE
         ours == CASE m.type = "bye" -> TRUE
                   [] m.type = "rematch" -> m.match = IF q.awaiting THEN q.match ELSE q.match + 1
                   [] OTHER -> m.match = q.match
     IN /\ oldActed' = (oldActed \/ (acts /\ ~ours))
        /\ refused' = (refused \/ (acts /\ m.type = "hello" /\ q.handshake))
        /\ CASE ~acts -> Ignore(s, l)
             [] acts /\ m.type = "bye" -> Fail(s, l)
             [] acts /\ m.type = "reject" -> Fail(s, l)
             [] acts /\ m.type = "hello" ->
                  IF q.handshake THEN Fail(s, LinkSend(l, s, Msg(s, "reject")))
                  ELSE Become(l, s, [q EXCEPT !.opp = m.char, !.handshake = TRUE],
                         <<[type |-> "welcome", match |-> q.match, seed |-> q.seed, char |-> q.me,
                            rules |-> q.rules, rev |-> q.rev]>>)
             [] acts /\ m.type = "welcome" ->
                  Become(l, s, [q EXCEPT !.opp = m.char, !.seed = m.seed, !.handshake = TRUE,
                                         !.rules = m.rules, !.rev = m.rev], << >>)
             [] acts /\ m.type = "pick" -> Become(l, s, [q EXCEPT !.opp = m.char], << >>)
             [] acts /\ m.type = "ready" ->
                  IF s = Host /\ m.ready /\ m.rev /= q.rev /\ Has("ready names rules")
                  THEN Ignore(s, l)
                  ELSE Become(l, s, [q EXCEPT !.oppReady = m.ready], << >>)
             [] acts /\ m.type = "rules" ->
                  Become(l, s, [q EXCEPT !.rules = m.rules, !.rev = m.rev,
                                         !.ready = IF Has("change unticks guest") THEN FALSE ELSE @], << >>)
             [] acts /\ m.type = "start" ->
                  LET n == IF Has("start picks") THEN [q EXCEPT !.me = m.guest, !.opp = m.host] ELSE q
                  IN /\ p' = [p EXCEPT ![s] = [n EXCEPT !.at = "InRun"]]
                     /\ link' = l
                     /\ began' = [began EXCEPT ![s] = [match |-> n.match, seed |-> n.seed, host |-> n.opp, guest |-> n.me,
                                                      rules |-> n.rules]]
                     /\ UNCHANGED unseen
             [] acts /\ m.type = "decided" ->
                  /\ p' = [p EXCEPT ![s] = ShowResult([q EXCEPT !.oppDecided = TRUE])]
                  /\ link' = l /\ UNCHANGED <<began, unseen>>
             [] acts /\ m.type = "about the match" -> Ignore(s, l)
             [] acts /\ m.type = "rematch" ->
                  IF q.awaiting
                  THEN Become(l, s, [q EXCEPT !.awaiting = FALSE, !.helloSent = TRUE], Greeting(s, q))
                  ELSE Become(l, s, [q EXCEPT !.wants = TRUE], << >>)

(* "connection closed", or "link timeout" after a cut. Pump looks at the    *)
(* connection before it reads, so by then everything has been read.        *)
SeeClosed(s) ==
  /\ Pumps(s) /\ ~LinkCanRead(link, s)
  /\ ~LinkConnected(link, s) \/ link.cut
  /\ Fail(s, link)
  /\ UNCHANGED <<oldActed, refused>>

Arrive(s) ==
  /\ LinkCanArrive(link, s)
  /\ link' = IF p[Other(s)].at = "Gone" THEN [link EXCEPT !.wire[s] = Tail(@)] ELSE LinkArrive(link, s)
  /\ UNCHANGED <<p, began, oldActed, unseen, refused>>
Cut == MayCut /\ ~link.cut /\ link' = LinkCut(link) /\ UNCHANGED <<p, began, oldActed, unseen, refused>>

----------------------------------------------------------------------------
(* What goes on by itself.                                                 *)
Runs == \E s \in Sides : Open(s) \/ OpenRematch(s) \/ Arrive(s) \/ Read(s) \/ SeeClosed(s)

Next ==
  \/ Cut
  \/ Runs
  \/ SetRules
  \/ \E s \in Sides :
       \/ Ready(s) \/ Unready(s) \/ PressRematch(s) \/ Leave(s) \/ Crash(s)
       \/ Decide(s) \/ SendLate(s)
       \/ \E c \in Characters : Pick(s, c)

(* The games and the network carry on. A player never has to do anything.  *)
(* One condition for all of Runs is enough, and quick to check: nothing    *)
(* here can go on for ever, so in the end every step of it is taken.       *)
Spec == Init /\ [][Next]_vars /\ WF_vars(Runs)

----------------------------------------------------------------------------
(* What must never happen                                                  *)

(* Both play the same match: same seed, same two characters, same rules.   *)
SameMatch == began[Host].match = began[Guest].match => began[Host] = began[Guest]

(* The guest never plays a match that the host does not.                   *)
GuestNeverAlone == began[Guest].match <= began[Host].match

(* No message of one match acts on another.                                *)
NoOldMessage == ~oldActed

(* Two players with the same build are never turned away.                  *)
NobodyRefused == ~refused

(* A match never starts on rules that the guest had not seen when they     *)
(* pressed Ready.                                                          *)
NoUnseenRules == ~unseen

(* While one player waits for the other's Rematch, that player can still   *)
(* press it, unless the link is gone.                                      *)
RematchStillWorks == \A s \in Sides :
  (p[s].at = "Lobby" /\ p[s].awaiting /\ p[Other(s)].at = "Result") => LinkConnected(link, Other(s))

(* New rules that the guest has not read yet.                             *)
RulesOnTheWay == \/ \E i \in 1..Len(link.wire[Host]) : link.wire[Host][i].type = "rules"
                 \/ \E i \in 1..Len(link.inbox[Guest]) : link.inbox[Guest][i].type = "rules"

(* Once everything has arrived, each lobby shows what the other player has *)
(* picked and set, and whether they are ready.                             *)
LobbyIsTrue == \A s \in Sides :
  LET o == Other(s) IN
  ( /\ p[s].at = "Lobby" /\ p[o].at = "Lobby" /\ p[s].match = p[o].match
    /\ p[s].handshake /\ p[o].handshake /\ ~link.cut
    /\ link.wire[o] = << >> /\ link.inbox[s] = << >>
    /\ ~RulesOnTheWay )
  => /\ p[s].opp = p[o].me /\ p[s].oppReady = p[o].ready /\ p[s].seed = p[o].seed
     /\ p[s].rules = p[o].rules /\ p[s].rev = p[o].rev

(* What must happen in the end                                             *)

Broken == link.cut \/ \E s \in Sides : p[s].at = "Gone"
BothBegan(n) == \A s \in Sides : began[s].match >= n

(* If one leaves, or the link fails, the other is told.                    *)
NobodyLeftWaiting == Broken ~> \A s \in Sides : p[s].at = "Gone"

(* Two players in the same lobby can press Ready.                          *)
BothMeet == \A n \in 1..Matches :
  (\A s \in Sides : p[s].at = "Lobby" /\ p[s].match = n)
  ~> (Broken \/ BothBegan(n) \/ \A s \in Sides : p[s].match = n /\ p[s].handshake)

(* Two ready players start, unless one takes it back in time.              *)
BothReadyStart == \A n \in 1..Matches :
  (\A s \in Sides : p[s].match = n /\ p[s].ready)
  ~> (Broken \/ BothBegan(n) \/ \E s \in Sides : p[s].match = n /\ ~p[s].ready)

(* If the host starts, so does the guest.                                  *)
BothStart == \A n \in 1..Matches : (began[Host].match = n) ~> (Broken \/ BothBegan(n))

(* Not a rule: "this never happens". Its .fails.cfg shows that the model   *)
(* does reach the last match, so the rules above are not empty.            *)
NeverLastMatch == \E s \in Sides : began[s].match < Matches
===========================================================================
