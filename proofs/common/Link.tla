------------------------------- MODULE Link -------------------------------
(* The connection between the two games, shared by every model here.       *)
(* It follows ITransport as TcpTransport and SteamTransport implement it: *)
(* frames arrive in order and at most once, and what was sent before a    *)
(* close can still be read after it.                                      *)
(*                                                                        *)
(* A model keeps one link in a variable and changes it with the operators *)
(* below, for example  link' = LinkSend(link, Host, [type |-> "ready"]).  *)
(* Sides are 1 (the host) and 2 (the guest).                              *)
EXTENDS Naturals, Sequences

Host == 1
Guest == 2
Sides == {Host, Guest}
Other(s) == 3 - s

(* wire:  sent by a side, not arrived yet.                                *)
(* inbox: arrived for a side, not read by its Pump yet.                   *)
(* open:  the side has not closed its end.                                *)
(* cut:   the network failed. Neither end is told at that moment. In the  *)
(*        code each side finds out later, on its own (NetSession.Pump's   *)
(*        link timeout, or the transport giving up) and closes its end. A *)
(*        model writes that as its own action, enabled by cut, which does *)
(*        LinkClose for that side. Without it a side waits for ever.      *)
NewLink == [wire |-> <<<< >>, << >>>>, inbox |-> <<<< >>, << >>>>,
            open |-> <<TRUE, TRUE>>, cut |-> FALSE]

(* ITransport.IsConnected. A side learns that the other one closed once   *)
(* everything sent before the close has arrived. That can be before its   *)
(* Pump has read it, so IsLinkOpen can be false with frames still unread. *)
LinkConnected(l, me) ==
  /\ l.open[me]
  /\ \/ l.open[Other(me)]
     \/ l.cut
     \/ l.wire[Other(me)] /= << >>

(* ITransport.Send. LinkConnected(l, me) is the value it returns. After a *)
(* cut it still returns true, but the frame is lost.                      *)
LinkSend(l, me, m) ==
  IF LinkConnected(l, me) /\ ~l.cut
  THEN [l EXCEPT !.wire[me] = Append(@, m)]
  ELSE l

LinkCanArrive(l, from) == l.wire[from] /= << >>
LinkArrive(l, from) ==
  [l EXCEPT !.wire[from] = Tail(@),
            !.inbox[Other(from)] = Append(@, Head(l.wire[from]))]

(* ITransport.TryReceive.                                                 *)
LinkCanRead(l, me) == l.inbox[me] /= << >>
LinkNext(l, me) == Head(l.inbox[me])
LinkTake(l, me) == [l EXCEPT !.inbox[me] = Tail(@)]

LinkClose(l, me) == [l EXCEPT !.open[me] = FALSE]

(* The network fails: frames on their way are lost, and so is everything  *)
(* sent from now on.                                                      *)
LinkCut(l) == [l EXCEPT !.cut = TRUE, !.wire = <<<< >>, << >>>>]
===========================================================================
