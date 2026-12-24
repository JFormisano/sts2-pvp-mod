# Old-against-new comparisons

For the code cleanup: proof that a change left the game playing the same. None of these need the game.
Run from anywhere in the repository with `dotnet run -c Release --project tools/Compare -- <command>`.

| Command | What it does |
|---|---|
| `against <commit>` | Builds the duel engine and card translation as they were at `<commit>` and as they are in your files, then compares 100,000 random duels (every turn's events, state, result and planning preview) and every table entry's translation, including the message sent to the other player. Also times both engines. About 4 minutes. |
| `tests` | Runs every test project and compares the names of the tests that ran with `baseline/tests.txt`. A missing name fails. |
| `tests record` | Replaces the starting list. Only for a change that means to move or add tests. |
| `logs <old> <new>` | Compares every `RESOLVED` line (turn, HP, hash, result) in the game logs of two folders, such as two copies of `tests/autoplay/out`. |
| `speed` | Time and memory per turn of the duel engine. Times vary by a few percent between runs, so compare two taken on one machine. |
| `show engine <seed>`, `show cards <key>` | Everything behind one line of a difference. Run it on both versions and diff the output. |

`<commit>` has to be the cleanup groundwork or newer.

## A difference that is meant

A tidy-up must show none. A bug fix shows some, and they are listed in `accepted/<bug>.txt`: a `#` line that says why, then the exact lines.
`against` writes what is not yet listed to `proposed.txt`; move those lines into `accepted/` only after checking that the bug explains each kind.
A blank line ends a reason. A listed line passes only that exact change, so anything else still fails. For a test that is meant to go,
the line is `test gone <project> | <test name>`.

A power added to the engine goes at the end of `RandomDuels.AllPowers`. Adding one changes which duels the seeds make, on both sides alike.
