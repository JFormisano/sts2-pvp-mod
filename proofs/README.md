# Proofs

TLA+ models of the parts of the mod where two games run at once and the order of messages matters. The checker (TLC) tries every order in which things can happen, up to the small sizes set in the model, and prints the steps to any broken rule.

A model is a description of the code, not the code itself. It can only find mistakes in the design it describes, so each one has to be kept in step with its C# (see "Drift").

## Running

Needs Java 11 or later, `git` and `bash` (Git Bash on Windows). The checker is downloaded once, at a fixed version.

```
proofs/run.sh                 # every model, after the drift check
proofs/run.sh link            # one folder
proofs/run.sh drift           # only: has the code changed since? Instant, no Java
proofs/run.sh accept link     # the model matches today's code again
```

Exit code 0 means everything is as expected. There is no CI, so run it by hand.

## Layout

```
proofs/
  common/Link.tla        the connection between the two games; every model uses it
  link/                  checks Link itself, and is the example to copy
  lobby/                 the lobby and Rematch
  <folder>/
    <Model>.tla          the model
    <Model>.cfg          sizes, rules to check. Must pass
    <Model>.<what>.cfg   the same model with other sizes or switches. Must pass
    <Model>.<what>.fails.cfg   must break its rule
    covers.txt           the C# files the model describes
```

A `.fails.cfg` is used for two things: to show that a rule can really catch something (switch a safeguard of the code off and the rule has to break), and to record a limit we know of and accept.

## Writing a model

- Use the names of the C# code: phases, messages, methods. One action for each public call or message handled, with a comment naming the method. Everything a single call does is one step, because each session runs on one thread.
- Leave out what cannot change the answer: card effects, text, progress nobody acts on. Say in the module's header what is left out.
- Put sizes and optional behavior (a fault, a safeguard, a planned feature) in `CONSTANTS`, so later work can extend the model instead of copying it.
- Check both kinds of rule: what must never happen (`INVARIANTS`), and what must happen in the end, so nobody is stuck (`PROPERTY`).
- Keep the whole folder under about two minutes on four cores.

## When a model finds something

1. Compare the steps with the C# code. If the code does something else, the model is wrong: fix it.
2. Compare it with the agreed limits in `docs/match-flow-api.md`. Those are not bugs. Give them a `.fails.cfg`.
3. Otherwise write a C# test that follows the same steps and fails. `tests/MatchFlow.Tests/Support/SteppedLink.cs` delivers messages one at a time. Only then is it a bug.

## Drift

`covers.txt` holds the git hash of each covered file as it was when the model was last compared with it. To start one, write a line `0 <path from the repo root>` for each file and run `accept`. After any change to one of them, `proofs/run.sh drift` prints `CHANGED` and fails. Read the change, update the model if the behavior is different, run it, then run `accept`. Do not `accept` without reading the change.

## Not modeled

The duel rules in `src/DuelCore` have no proof. They are one deterministic function that both games run, with about 90 powers, so a proof would mean writing the engine a second time. Random duels compared with the seats swapped find the same mistakes for far less work.
