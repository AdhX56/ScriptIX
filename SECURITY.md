# Security policy

ScriptIX generates scripts that run as root on production servers, so security reports are treated with priority.

## Supported versions

| Version | Supported |
|---|---|
| 2.10.x (this repository) | Reports accepted; fixes ship in ScriptIX Pro (paid) |
| 2.9.x and earlier | No. Regenerate scripts with 2.10.0; exported scripts keep the runtime they were generated with. |

## Reporting a vulnerability

Do not open a public issue for a vulnerability.

Report it privately through GitHub (on the repository page, **Security > Report a vulnerability**) or to the maintainer address in [SUPPORT.md](SUPPORT.md#updates-and-support). Include:

- the ScriptIX version (`scriptix-cli version`, or `scriptix version` on a server);
- the component: Windows application, command line tool, generated script, or the `scriptix` package;
- the target platform and shell, where relevant;
- the steps to reproduce, and the impact you expect.

You will receive an acknowledgement. Fixes are made in ScriptIX Pro, the paid edition; where a problem affects this public version, a mitigation is described in the advisory.

## Scope

In scope, for example: command or shell injection through any input (rule files, SCAP content, option values, file names); a way to make a modifying run skip its confirmation, snapshot or integrity check; secrets written to logs, results or reports; a signature, approval or checksum check that can be bypassed; evidence on a collector that can be overwritten.

Out of scope: findings that require an attacker who is already root on the target server, and the content of third-party benchmarks.
