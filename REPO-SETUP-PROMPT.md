# Paste this into the OpenCode session working on DebugContextBuilder

Set up version control and a PRIVATE GitHub repository for this project, then keep it up to date for the rest of the project. Do these steps in order and report what you verified after each one.

## One-time setup
1. Check state first: run `git status` and `git remote -v` in this folder. If it is already a repo or already has a remote, tell me and stop before changing anything.
2. If it is not a repo: `git init -b main`.
3. Git identity (repo-local only, do NOT touch global git config, and do NOT use my personal email):
   - `git config user.name "mourninggrace"`
   - get my numeric GitHub id with `gh api user --jq .id`, then
     `git config user.email "<id>+mourninggrace@users.noreply.github.com"`
4. Create `.gitignore` for .NET/WPF/Visual Studio. It must exclude at least: `bin/`, `obj/`, `publish/`, `.vs/`, `*.user`, `*.suo`, `TestResults/`, `*.log`, `*.db`, `*.sqlite`, `appsettings.*.local.json`, and the archived folder `_old-attempt-2026-12-05/`.
5. Create a short `README.md`: what the app does, how to build (`dotnet build`), how to publish (the exact `dotnet publish` command from AGENTS.md), how to run, and current status. Keep it honest: only describe what actually works right now.
6. Before the first commit, scan the files that will be committed for secrets (API keys, tokens, passwords, personal paths or emails). Show me anything suspicious. Do not commit it.
7. Make the first commit: `chore: initial project setup (AGENTS.md, NOTES.md, README, .gitignore)`. Stage files by name or by directory, not blindly with `git add .` until you have checked `git status`.
8. Create the repo and push:
   `gh repo create DebugContextBuilder --private --source . --remote origin --push --description "Windows tray tool that turns a highlighted error into a ready-to-use LLM debugging prompt (local Qwen)"`
9. Verify and show me the proof: `gh repo view --json visibility,url,defaultBranchRef` must say `PRIVATE`, and `git status` must be clean and up to date with `origin/main`. Give me the repo URL.

## Rules for the rest of the project
- **Commit after every working build step**, never a step that does not build and run. Use clear messages: `feat:`, `fix:`, `docs:`, `test:`, `chore:`. One logical change per commit.
- **Push after every commit** (`git push`). The remote copy is my backup.
- **Never** force-push, rewrite history, delete branches, or change the repo to public. If you think any of those is needed, stop and ask me.
- **Never commit** secrets, logs, databases, build output, or anything under `publish/`, `bin/`, `obj/`.
- Keep `NOTES.md` current (done / next / known problems) and commit it with each step. Update `README.md` whenever behavior, build steps or status change.
- Tag a milestone when I confirm a working version: `git tag -a v0.1.0 -m "..."` then `git push --tags`.
- At the end of every session: make sure everything is committed and pushed, then tell me the last commit hash and whether the working tree is clean.
- If `git` or `gh` fails twice for the same reason, stop and tell me the exact error instead of retrying.
