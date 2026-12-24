# Security

Please don't open a public issue for a security problem. Report it through
[GitHub's private vulnerability reporting](https://github.com/noahwaseaten/teambonk/security/advisories/new).
Only the latest version gets fixes.

Already known, and the way it works:

- The host is trusted, and a guest with a modified game can cheat inside a run. The host can remove them.
- With Steam only on (the default if the game starts with Steam) everything goes through Steam's relays, and codes (TS-...) contain the host's Steam account and no address.
- With it off, an invite code (TB-...) contains the host's IP address, and with a direct link you and the host see each other's. That traffic isn't encrypted.

What I'd like to hear about: a message from another player that crashes the game, writes files, runs code or changes a save, and
anything that lets a stranger into a lobby without the code.
