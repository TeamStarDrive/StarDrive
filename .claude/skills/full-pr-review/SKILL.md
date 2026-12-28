---
name: full-pr-review
description: Before opening a PR, launch three review agents (deep review, performance, house rules) over the FULL PR diff (all commits on the branch vs the base), apply the deep-review checklist, address findings, and record a HEAD marker so the gh-pr-create gate passes.
---

# Full PR review (before opening a PR)

Run this before `gh pr create`. It reviews the whole branch — every commit since the
base — not just the last commit, and records a marker the PR-create hook checks.

## Steps

1. Determine the base and gather the full PR diff.
   - **Base branch** is the branch the PR will target. Community PRs target the current
     `jupiter-1.60/fixes_NN` batch branch, not `main`. Ask the main repository, not `origin`
     (a fork's `origin` may lack the branch or hold a stale copy); the current one is the first
     line of
     `git ls-remote --sort=-v:refname --heads https://github.com/TeamStarDrive/StarDrive.git "jupiter-1.60/fixes_*"`.
     Fetch it under a name of its own and use that as `<base>`:
     `git fetch https://github.com/TeamStarDrive/StarDrive.git +jupiter-1.60/fixes_NN:refs/remotes/upstream/jupiter-1.60/fixes_NN`
     gives `<base>` = `upstream/jupiter-1.60/fixes_NN`. Maintainers merging a finished batch
     target `main`. Confirm with the user if unsure.
   - **Up to date?** If `git merge-base --is-ancestor <base> HEAD` fails, the base has moved on
     since this branch was cut. Ask the user whether to merge the base in first, so the review
     reads today's callers rather than the old tree. On a branch that already has a PR, prefer
     a merge: a rebase needs a force-push.
   - Then, in parallel:
     - `git rev-parse --abbrev-ref HEAD` — current branch.
     - `git log --oneline <base>..HEAD` — every commit that will be in the PR.
     - `git diff <base>...HEAD --stat` then `git diff <base>...HEAD` — the cumulative diff
       (three-dot: diff vs the merge-base, i.e. exactly what the PR introduces).

   If the diff is empty, stop and tell the user there is nothing to review.

2. Launch three review agents (`Agent`, `subagent_type: general-purpose`) in one message, so
   they run in parallel. None of them has this conversation's context — hand each a
   self-contained prompt containing:
   - The base branch, the list of commits, and the changed files with paths.
   - 1–3 sentences (synthesized by you, not delegated) on what the PR is trying to achieve.
   - Instruction to run `git diff <base>...HEAD -- <paths>` itself for the exact diff.
   - Its own task, below, and where to read the StarDrive checklist,
     `.claude/skills/self-review-before-commit/stardrive-checklist.md`. A branch cut before
     its "Performance" section existed has an old copy: if the checkout's copy lacks that
     section, have the agents read the base's copy with
     `git show <base>:.claude/skills/self-review-before-commit/stardrive-checklist.md`.
   - Ask for findings flagged by severity (blocker / nit) with file and line, skip praise.

   **Agent A, deep review (required — this is the point of the skill):**
     1. **Correctness / security / concurrency** — the usual.
     2. **Caller-impact pass** — for every method whose signature OR behavior changed,
        enumerate ALL callers (`grep`/`Grep` the repo) and verify the new behavior against
        each caller's intent. Diff-local reading misses regressions that only surface at a
        call site outside the diff (this is the class of bug that has slipped through before).
     3. **StarDrive checklist pass** — read the checklist and check every item that applies:
        the threading rules between the UI and sim threads (defer-remove included), saves,
        player-facing text, mods and tests. Its "Code", "LINQ and loops" and "Performance"
        sections belong to agents B and C.
     4. **Exception-path pass** — for new IO / external-API / callback code, ask what can
        throw and whether failure is swallowed where it must be (e.g. attachments and
        telemetry callbacks must be best-effort and never derail the primary operation).
     5. **Sensitive-subsystem mode** — if the diff touches telemetry/logging, save/load,
        threading, or serialization, do a DEEPER pass and do not cap brevity. For these the
        bar is "would an external reviewer (Copilot) find zero valid issues?"
     6. **Codex impact** — for every gameplay, content or UI behaviour change in the PR,
        name each in-game Codex entry (`Codex*Text` tokens in game/Content/GameText.yaml,
        game/Content/Codex.yaml) and tooltip (game/Content/CodexHooks.yaml) that describes
        the old behaviour, by grepping GameText.yaml for the mechanic's words and numbers.
        A stale entry is a blocker: the text is updated in the same PR.
   Allow more than 300 words when sensitive-subsystem mode applies; otherwise keep it tight.

   **Agent B, performance:** read the checklist's "Performance" and "LINQ and loops"
   sections. Every added or changed line that runs every frame or every sim tick is a
   suspect. For each changed method, trace its callers up to a frame or tick entry point
   and state how often it runs and about how many times in a large late game. Report its
   cost there: allocations, square-of-count loops, work redone every frame that could be
   kept, extra draw calls, locks and IO. Also report work the PR moved from a rare path to
   a frequent one. Code that only runs once (load, a click, a screen opening) is not a
   finding. Under 300 words, unless it finds a blocker.

   **Agent C, house rules:** read the checklist's "Code" and "LINQ and loops" sections and
   check every added or changed line in the game projects (not tests or tools) against
   them. For each LINQ call, first check which method it binds to, because a call on an
   array, an `Array<T>` or an `IReadOnlyList<T>` is often the codebase's own helper; report
   a real LINQ call with the helper or loop to use instead. For each added or changed
   `for` or `foreach` loop, say whether one of the codebase's helpers does the same at no
   cost, by the checklist's rules (lambda captures nothing or code runs rarely, and not an
   inner loop over many objects every frame), and give the line to replace it with. Under
   300 words.

3. Triage the three reports together, merging findings two agents share: **blockers** (fix
   before PR), **nits** (surface to the user), **false positives** (note why dismissed).
   Fix blockers; commit the fixes. A loop-to-helper change from agent C rides in a commit of
   its own, so each fix stays reviewable by itself.

4. Present a short summary to the user. If blockers were found, propose/apply fixes and get
   confirmation. Only proceed once the branch is clean or findings are addressed.

5. **Review the fixes before opening the PR.** The fixes are the least-reviewed code in
   the branch — the review already ran, and a reviewer cannot catch the consequence of
   its own suggestion. Re-read the fix diff on its own and ask:
   - For a new early return, skipped initialization or swapped lookup: what does the
     object still owe downstream? Which fields stay at their defaults, and who reads
     them next? (PR #408 shipped a regression here: an early return left a Building
     with an unserialized `BID` of 0, and the next planet update threw on the sim
     thread. Both external reviewers found it; the in-house one could not, because it
     had proposed the change.)
   - Was the suggestion's *consequence* verified, or only its premise?
   - Does any new test pass with AND without the fix? Then it is not coverage.

6. Push and `gh pr create` as usual.

   OPTIONAL hard gate: if you've enabled the `gh pr create` PreToolUse hook in your own
   `.claude/settings.local.json` (see Notes), record the review marker LAST — after every fix
   is committed, so it captures the final HEAD:
   `git rev-parse HEAD > .claude/pr-review-passed`
   The hook blocks PR creation unless this marker equals the current HEAD, so any commit made
   after the review re-arms the gate and forces a re-review. Without the hook, this file is
   just a harmless local note.

## Notes

- Wait for all three agents' reports before triaging — you need every finding before
  opening the PR.
- An external reviewer (Copilot, or another model) is worth running as well: it reads only
  the code, with no stake in a fix the in-house agent suggested.
- This complements the `self-review-before-commit` skill (per-commit) — it does not replace
  it. The per-commit skill applies the same checklist and passes.
- If the user explicitly says "skip review" or "just open the PR," honor it: record the marker
  (`git rev-parse HEAD > .claude/pr-review-passed`) so the gate doesn't block them, and note
  that review was skipped at their request. The Codex impact grep (deep-review item 6) is still
  the minimum for a gameplay change: a one-line grep of GameText.yaml for the changed rule.
- OPTIONAL: to make this review a hard gate on `gh pr create` (mirroring a test-suite gate),
  add a `PreToolUse` / `Bash` hook to your own `.claude/settings.local.json` (gitignored,
  per-developer) that blocks unless the marker matches HEAD:
  `head=$(git rev-parse HEAD 2>/dev/null); marker=$(cat .claude/pr-review-passed 2>/dev/null); if [ -z "$marker" ] || [ "$head" != "$marker" ]; then echo "Blocking: run the full-pr-review skill first." >&2; exit 2; fi`
  guarded by `printf '%s' "$(cat)" | grep -qE 'gh(\.exe)?[^"]* pr create' || exit 0`.
