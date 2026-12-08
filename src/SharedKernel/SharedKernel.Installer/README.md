# PandaBear.SharedKernel.Installer

Render installation media from trusted site templates and independently supplied commissioning inputs. Each renderer takes data in memory and returns a result. The application owns the template, how it checks the observed disk identity, how it retrieves credentials, the media destination and the approval to install.

## Ubuntu autoinstall

Call `UbuntuAutoinstall.Render(template, host, commissioning)`. The host supplies the exact disk serial, hostname, username and authorized SSH public key. Collect the serial independently from the installation target and supply it through `UbuntuCommissioning` with the temporary disk unlock secret and password hash. The two serials must match ordinally and cannot contain wildcard selectors.

The renderer validates the Ed25519 public key and inserts the first Subiquity early command in the site’s block-style autoinstall mapping. The command waits for udev and counts whole block devices with the exact commissioned serial. Zero or multiple matches stop installation before storage configuration. Existing early commands run after this check.

Place each marker as a complete YAML mapping value or sequence item in the trusted native template. The renderer requires all six markers: `__DISK_SERIAL__`, `__HOSTNAME__`, `__USERNAME__`, `__SSH_PUBLIC_KEY__`, `__TEMPORARY_UNLOCK__` and `__PASSWORD_HASH__`. It quotes each value using JSON string escaping, which YAML accepts. A missing, unknown or misplaced marker fails before output. Optional packages, journal payloads, native commands and storage layout belong to the site template. Keep user-data private from rendering until the installer has consumed it; the document includes commissioning credentials.

## Debian preseed

Call `DebianPreseed.Render(template, storage, account, fullName, sshPublicKey)`. The four required markers are `__STORAGE__`, `__ACCOUNT__`, `__FULL_NAME__` and `__PUBLIC_KEY__`. The last marker expands to the canonical Base64 Ed25519 key blob suitable for the native bootstrap command. Host hardware detection, target disk checks and partitioning instructions belong to the reviewed storage fragment and native installer. The renderer validates the unprivileged account, display name and key before inserting any of them.

## Public boot media

`NoCloudSource.Render(publicDirectoryUrl)` returns a quoted GRUB argument for a site-declared HTTPS directory. This projection receives only the explicitly public locator. Credentials, query strings and fragments are rejected. Serve private commissioned seeds only over a separately controlled channel. The public boot argument cannot authenticate the downloaded seed or verify TLS configuration.

For artifacts that an installer fetches from a public URL, `UbuntuAutoinstall.InteractiveSeed` and `DebianPreseed.InteractiveSeed` return deterministic native documents. These projections take no site inventory or commissioning values. Ubuntu requests all interactive sections. Debian disables automatic mode and requests high-priority questions. Review any separately supplied boot arguments, installer configuration, and the delivery origin. Keep the public documents separate from private unattended input.
