# Dependency security review — Task05.01

## Summary

Three transitive NuGet packages with known vulnerability advisories were identified and upgraded. All advisories are resolved; `dotnet restore` reports no vulnerability warnings after the fix.

## Advisory table

| Package | Advisory IDs | Severity | Vulnerable version | Fixed version | LUMOS exposure | Resolution |
|---|---|---|---|---|---|---|
| `SQLitePCLRaw.lib.e_sqlite3` | GHSA-2m69-gcr7-jv3q | High | ≤ 2.1.11 | ≥ 2.1.12 | Native SQLite library used by EF Core Sqlite provider. LUMOS does not call SQLite directly; all access is through EF Core. | Upgraded to 2.1.14 (bundles SQLite 3.53.3). |
| `System.Security.Cryptography.Pkcs` | GHSA-2fmv-rv2c-59x7, GHSA-846f-f764-76mx | Moderate, High | ≤ 10.0.0 | ≥ 10.0.1 | Pulled in transitively by `Microsoft.Data.SqlClient` (EF Core SqlServer provider). LUMOS performs no PKCS operations. | Upgraded to 10.0.16 (latest 10.x patch). |
| `System.Security.Cryptography.Xml` | GHSA-23rf-6693-g89p through GHSA-w3x6-4m5h-cxqf (8 advisories) | High | ≤ 10.0.0 | ≥ 10.0.1 | Pulled in transitively by `Microsoft.Data.SqlClient`. LUMOS performs no XML digital signature operations. | Upgraded to 10.0.16 (latest 10.x patch). |

## Why `PackageReference Update` alone is insufficient

`PackageReference Update` in `Directory.Build.props` is a modify operation that applies only to items that already exist as direct references in the project file at evaluation time. It cannot add or override packages that appear only as transitive (indirect) dependencies.

`Lumos.Brain` has zero direct NuGet package references — only `ProjectReference` items. Its dependency on `SQLitePCLRaw.lib.e_sqlite3` is entirely transitive via:

```
Lumos.Brain → Lumos.Persistence → Microsoft.EntityFrameworkCore.Sqlite → SQLitePCLRaw.bundle_e_sqlite3 → SQLitePCLRaw.lib.e_sqlite3
```

Because `Lumos.Brain.csproj` has no `PackageReference Include` for `SQLitePCLRaw.lib.e_sqlite3`, the `Update` item in `Directory.Build.props` has no matching item to modify and silently does nothing for that project.

The same applies to `Lumos.Cloud`, `Lumos.Agent`, `Lumos.Windows`, and `Lumos.Tests` for the cryptography packages: they all receive those packages transitively through `Lumos.Persistence` → `Microsoft.EntityFrameworkCore.SqlServer` → `Microsoft.Data.SqlClient`.

## Fix approach

The fix combines two mechanisms:

**1. `PackageReference Include` in `Lumos.Persistence.csproj`**

Adding the vulnerable packages as direct references in `Lumos.Persistence.csproj` pins their versions in the NuGet resolution graph. NuGet uses a "nearest version wins" rule: a direct reference at a specific version always wins over a transitive reference at a lower version. Because all downstream projects (`Lumos.Brain`, `Lumos.Cloud`, `Lumos.Agent`, `Lumos.Windows`, `Lumos.Tests`) depend on `Lumos.Persistence`, the pinned versions propagate through the entire dependency graph.

```xml
<!-- In Lumos.Persistence.csproj -->
<PackageReference Include="SQLitePCLRaw.lib.e_sqlite3"       Version="2.1.14" />
<PackageReference Include="SQLitePCLRaw.bundle_e_sqlite3"    Version="2.1.14" />
<PackageReference Include="SQLitePCLRaw.core"                Version="2.1.14" />
<PackageReference Include="SQLitePCLRaw.provider.e_sqlite3"  Version="2.1.14" />
<PackageReference Include="System.Security.Cryptography.Pkcs" Version="10.0.16" />
<PackageReference Include="System.Security.Cryptography.Xml"  Version="10.0.16" />
```

The SQLitePCLRaw packages are released as a monorepo and must all be updated to the same version for the native-managed interface to remain consistent.

**2. `PackageReference Update` in `Directory.Build.props`**

The `Update` entries remain in `Directory.Build.props` as defense-in-depth. They apply to any project that happens to add a direct reference to these packages in the future, ensuring that adding such a reference would not silently introduce the old vulnerable version.

## Residual risk statement

After the upgrade:

- **SQLitePCLRaw**: LUMOS uses SQLite exclusively through EF Core's abstraction layer for read/write access to the local database. The native library is not called directly. The buffer overflow in earlier versions required crafted SQL or file content to trigger; EF Core-generated queries are parameterized and not attacker-influenced.
- **System.Security.Cryptography.Pkcs**: LUMOS performs no PKCS#7/CMS operations. The package is pulled in solely to satisfy `Microsoft.Data.SqlClient`'s dependency chain. The vulnerabilities (SignedCms processing flaws) are not reachable through any LUMOS code path.
- **System.Security.Cryptography.Xml**: LUMOS performs no XML digital signature or XML canonicalization operations. The package is similarly unreachable through any LUMOS code path.

No vulnerability suppression (`NuGetAuditSuppress`) was used. All fixes are substantive version upgrades to patched releases.
