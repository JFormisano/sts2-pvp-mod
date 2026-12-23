----------------------------- MODULE LinkCheck -----------------------------
(* Checks the shared Link module, and shows how a model uses it: both     *)
(* sides send numbered frames, and may close; the network may fail.       *)
EXTENDS Link, FiniteSets

CONSTANTS Frames,     \* how many frames each side may send
          MayCut      \* TRUE: the network may fail

VARIABLES link,
          sent,       \* per side, how many frames Send accepted
          got         \* per side, the frames it has read

vars == <<link, sent, got>>

Init == link = NewLink /\ sent = <<0, 0>> /\ got = <<<< >>, << >>>>

Send(s) ==
  /\ sent[s] < Frames
  /\ LinkConnected(link, s)
  /\ link' = LinkSend(link, s, sent[s] + 1)
  /\ sent' = [sent EXCEPT ![s] = @ + 1]
  /\ UNCHANGED got

Arrive(s) == LinkCanArrive(link, s) /\ link' = LinkArrive(link, s) /\ UNCHANGED <<sent, got>>

Read(s) ==
  /\ LinkCanRead(link, s)
  /\ got' = [got EXCEPT ![s] = Append(@, LinkNext(link, s))]
  /\ link' = LinkTake(link, s)
  /\ UNCHANGED sent

Close(s) == link.open[s] /\ link' = LinkClose(link, s) /\ UNCHANGED <<sent, got>>
Cut == MayCut /\ ~link.cut /\ link' = LinkCut(link) /\ UNCHANGED <<sent, got>>

Next == Cut \/ \E s \in Sides : Send(s) \/ Arrive(s) \/ Read(s) \/ Close(s)
Spec == Init /\ [][Next]_vars /\ \A s \in Sides : WF_vars(Arrive(s)) /\ WF_vars(Read(s))

(* Nothing is reordered, repeated or made up.                             *)
InOrder == \A s \in Sides :
  /\ Len(got[s]) <= sent[Other(s)]
  /\ \A i \in 1..Len(got[s]) : got[s][i] = i

(* While both ends are open, and the network works, nothing is missing.   *)
NothingLost == ~link.cut => \A s \in Sides :
  Len(got[s]) + Len(link.inbox[s]) + Len(link.wire[Other(s)]) = sent[Other(s)]

(* Everything sent is read in the end, even what was sent before a close. *)
AllRead == \A s \in Sides : \A n \in 1..Frames :
  (sent[s] = n) ~> (Len(got[Other(s)]) >= n)
===========================================================================
