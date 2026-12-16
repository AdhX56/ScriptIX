# Security policy

ScriptIX generates scripts that run as root on production servers, so security reports are treated with priority.

## Supported versions

| Version | Supported |
|---|---|
| 2.10.x | Yes |
| 2.9.x | Security fixes only |
| Earlier | No. Regenerate scripts with the current version; exported scripts keep the runtime they were generated with. |

## Reporting a vulnerability

Do not open a public issue for a vulnerability.

Report it privately through GitHub: on the repository page, select **Security > Report a vulnerability**. Include:

- the ScriptIX version (`scriptix-cli version`, or `scriptix version` on a server);
- the component: Windows application, command line tool, generated script, or the `scriptix` package;
- the target platform and shell, where relevant;
- the steps to reproduce, and the impact you expect.

You will receive an acknowledgement, and a fix or a mitigation will be published in a new release with a note in [CHANGELOG.md](CHANGELOG.md).

## Scope

In scope, for example: command or shell injection through any input (rule files, SCAP content, option values, file names); a way to make a modifying run skip its confirmation, snapshot or integrity check; secrets written to logs, results or reports; a signature, approval or checksum check that can be bypassed; evidence on a collector that can be overwritten.

Out of scope: findings that require an attacker who is already root on the target server, and the content of third-party benchmarks.
