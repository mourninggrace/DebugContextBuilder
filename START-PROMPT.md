# Paste this into a NEW OpenCode session opened in this folder

Read `AGENTS.md` in this folder completely. It is the full spec and the rules.

Build the Debug Context Builder app, and ONLY this app, following the build order in AGENTS.md.

Working rules for this session:
1. First, reply with a short plan (max 15 lines) and any questions. Wait for me to say "go".
2. Work one build step at a time. After each step: build it, RUN the app, confirm it opens and stays open, run the tests, then `git commit`. Report what you verified, not just what you wrote.
3. Do not move to the next step until the current one runs.
4. If something fails twice, stop and tell me what you tried instead of looping.
5. Keep a running `NOTES.md` (what is done, what is next, known problems) so a new session can continue from it.
6. Do not touch the llama-server on port 8080 and do not edit OpenCode config files.
7. Stop and report after finishing steps 1-3 so I can review before you continue. We will do the rest in later sessions.
