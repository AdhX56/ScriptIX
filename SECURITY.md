# Security policy

The scripts ScriptIX generates run as root on production servers, so security reports get looked at before anything else.

## Supported versions

| Version | Supported |
|---|---|
| 2.10.x (this repository) | Reports are accepted. Fixes are released in ScriptIX Pro, the paid edition. |
| 2.9.x and earlier | No. Generate your scripts again with 2.10.0, because an exported script keeps the runtime it was built with. |

## Reporting a problem

Please don't open a public issue for a security problem.

You can report it privately on GitHub, under **Security > Report a vulnerability** on the repository page, or write to the maintainer at the address in [SUPPORT.md](SUPPORT.md#updates-and-support). It helps to include:

- the ScriptIX version (`scriptix-cli version`, or `scriptix version` on a server)
- which part is affected: the Windows app, the command-line tool, a generated script or the `scriptix` package
- the server's platform and shell, if that's relevant
- how to reproduce it, and what you think an attacker could do with it

You'll get a reply to say the report has arrived. Fixes go into ScriptIX Pro. If the problem also affects this free version, the advisory will explain how to work around it.

## What counts

Examples of what we want to hear about:

- a way to inject commands through any input, such as a rule file, SCAP content, an option value or a file name
- a way to make a run change the server without asking, without its snapshot or without checking its checksum
- passwords or keys ending up in logs, results or reports
- a way around the signature, approval or checksum checks
- a way to overwrite evidence on a collector

Problems that need an attacker who already has root on the server are out of scope, and so is the content of third-party benchmarks.
