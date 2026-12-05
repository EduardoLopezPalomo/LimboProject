# Ciro's Vengeance

A Unity 6 third-person action game, in development.

This file is a **pointer**. It does not hold the workflow, the rules, or the backlog - it says where
they live and how to enter. If you find a rule repeated here and there, the vault is the source and
this copy is the bug.

---

## Everything else lives in the Obsidian vault

Vault root: `C:\Users\super\Desktop\dev\ciros` (outside the repo, its own git repo, versioned).
Reach it through the Obsidian MCP tools, or the filesystem - see the cache warning below.

| You need | Go to |
|---|---|
| The session protocol and how to write in the vault | `08 Agents\Agents Home.md` |
| **Read before acting**: Definition of Done, verification ladder, code rules, git rule | `08 Agents\Working Agreement.md` |
| What is open, what is blocked on you, current baselines | `08 Agents\Dashboard.md` |
| One open item | `08 Agents\Tasks\T-### …` |
| One question waiting on you, or a decision already made | `08 Agents\Decisions\D-## …` - index: `08 Agents\Decisions Answered.md` |
| What a past pass actually did and how it was verified | `08 Agents\Reports\YYYY-MM-DD …` |
| A recipe for doing X in this repo | `08 Agents\Reference\` |
| How the game works (systems, architecture, content) | vault folders `01`-`07` |
| Every first-party script, by folder | `06 Script Index\` |

The ex-repo `MEMORY.md`, `NOTES.md` and `SYSTEMS_REVIEW_PLAN.md` were split into `08 Agents\` on
2026-11-10; originals are in `08 Agents\_Archive\` and are not to be edited.

## Enter a session in this order

1. `08 Agents\Dashboard.md` - what is open, what waits on you.
2. `08 Agents\Working Agreement.md` - **before the first edit**, not after. It is short.
3. The one `08 Agents\Tasks\T-###` file you are working on.
4. At the end of the pass: a `Reports\` file, the task file updated, `Dashboard.md` refreshed.

## The two rules worth repeating here

- **Git, two rules.** In **this repo**: do NOT commit on your own — leave changes unstaged for the user to review.
  In the **vault**: commit freely, every session (user decision 2026-11-18) — but never push, and never commit
  `.obsidian/plugins/`. `08 Agents\Working Agreement.md` section 1 is the full rule.
- **The filesystem beats the Obsidian index.** A moved note keeps answering searches at its old path
  with its old frontmatter, so a query can hand back a closed task as open (9 measured 2026-11-18).
  Confirm a hit exists on disk before acting on it. `08 Agents\Tools\Check-Vault.ps1` is the
  disk-side answer to "what is open".

## Environment

Windows, with PowerShell available. Windows PowerShell 5.1 reads `.ps1` as ANSI, so keep scripts ASCII.