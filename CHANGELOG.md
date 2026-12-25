# Changelog
All notable changes to this project will be documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

<!--
Please ADD ALL Changes to the UNRELEASED SECTION and not a specific release
-->

## [Unreleased]
### Security
- Harden package cache path handling against path traversal (#99)
- Moved runtime image to gcr.io/distroless/cc-debian13 by digest, fixing libc6 CVE-2026-136270 (#159)
### Added
- Add X-Server response header middleware that appends the server hostname to every HTTP response
- Enable trimmed publish for the service
- Tests to achieve 100% line coverage across all testable projects
- Enable Native AOT compilation for published service
- Return 304 Not Modified from JsonMiddleware when If-None-Match matches the response ETag (#101)
- Added a --self-test switch, run in the Docker final stage to fail broken builds (#136)
- Filtering section (IncludePreRelease, MaxVersions) for registration and flat indexes - #143
- Optional Filtering:MinAge hides newer package versions from registration and flat indexes (#144)
- Filtering.MinAgeExempt setting to exempt allow-listed package IDs from the MinAge hold
- Optional Filtering:HideVulnerable hides vulnerable versions that have a newer clean one (#154)
- Stats: served package version downloads, first/last served and status, via GET /stats
### Fixed
- Logging:LogLevel category overrides now apply, so ASP.NET Core request lines stay quiet (#148)
- Use EphemeralKeySet when loading HTTPS certificate to fix Docker container startup failure
- Re-enabled Native AOT and trimming, using SuppressTrimAnalysisWarnings for third-party IL2104
- Cache file writes are now atomic (write-to-temp-then-rename) to prevent corrupt cache entries
- Mixed-case upstream host names in the nuget.org index are now proxied correctly (#104)
- Fixed pre-commit build checks: MSBuild path separators, PackageReference assets and test packages
- Fixed OpenSSL CVE-2026-45447 in the container image by moving to the 10.0-noble-chiseled base tag
- Search and autocomplete now forward the query string and route to the right search upstream (#98)
- Normalise weak upstream ETags via a shared ETagExtensions helper to prevent 500s (#97)
- Proxy configuration is validated at startup so misconfiguration fails fast instead of 500s (#105)
- Corrected misspelled vulnerability path prefix so extended JSON cache max-age is applied (#103)
- Build check errors: removed the pre-release ILCompiler pin and the obsolete binder generator
- Benchmark test now runs in-process so the net11.0 toolchain no longer fails the pre-commit build
- Duplicate logging EventId for CachedPackage - #139
- Always hide unlisted and deprecated versions from flat-container and registration version listings
- Corrected the misspelt RepositoryUrl in the Server project
### Changed
- Dependencies - Updated Credfeto.Version.Information.Generator to 1.0.125.1199
- Dependencies - Updated FunFair.CodeAnalysis to 7.2.0.1978
- Dependencies - Updated Meziantou.Analyzer to 3.0.86
- Dependencies - Updated Credfeto.Docker.HealthCheck.Http.Client to 0.0.65.765
- Dependencies - Updated FunFair.Test.Common to 6.2.25.2243
- Dependencies - Updated FunFair.Test.Source.Generator to 6.2.25.2243
- Dependencies - Updated Microsoft.Extensions to 10.0.8
- perf: Replace JSON+Base64Url cache format with binary format to avoid per-request decompression
- perf: Stream .nupkg package downloads and cache reads instead of buffering in memory (#100)
- Target .NET 11 (net11.0) in all projects
- Container base image moved to the .NET 11 runtime-deps 11.0-resolute-chiseled image
- Enable the runtime-async compiler feature across all projects for more efficient async scheduling
- Replaced Microsoft.Extensions.Http.Polly with Microsoft.Extensions.Http.Resilience - #139
- Path lookup sets now use FrozenSet for faster, immutable lookups - #139
- Restricted Credfeto.Nuget.Proxy.Server RuntimeIdentifiers to linux-x64 only - #142
- Docker - Pin runtime-deps base image to 11.0-resolute-chiseled by digest
- SDK - Updated DotNet SDK to 11.0.101
- ProxyServerConfig.PublicUrl is now a Uri, removing the suppressed CA1056 finding (#166)
- Use shared FunFair test spies for stream and HttpContent in NupkgSourceTests
- Dependencies - Updated FunFair.Test.Common and Source Generator to 6.4.8.3147
- Removed suppressed MA0109 analyzer finding in NugetResources
- Use ILogger<CachingTeeStream> and remove suppressed FFS0024 in CachingTeeStream
- Removed suppressed CA2000 in FileSystemPackageStorage by making stream ownership explicit
- CachingTeeStream now disposes its source stream, removing CA2213 suppression
- Removed suppressed IL2026/IL3050 findings from the /ping endpoint registration
- Removed CA2000/CSE007 suppression from Serilog logging configuration in ServerStartup
- Removed suppressed S3267 in ApiNugetOrgJsonIndexTransformer by simplifying loop with LINQ
- Removed suppressed RCS1231 in JsonIndexTransformerBase.DoIndexReplacementAsync
- Registration index filtering logs through a typed logger, removing the FFS0024 suppression (#163)
- Removed suppressed CS0164 in generated RegexGenerator code
- Removed suppressed MA0045 in StatsStore by loading stats asynchronously (#183)
- Removed suppressed IL2026/IL3050 findings from ServerStartup options binding (#174)
### Deprecated
### Removed
- Serilog.Enrichers.Demystifier as Ben.Demystifier is incompatible with Native AOT
### Deployment Changes

<!--
Releases that have at least been deployed to staging, BUT NOT necessarily released to live.  Changes should be moved from [Unreleased] into here as they are merged into the appropriate release branch
-->

## [0.0.113] - 2026-05-13
### Changed
- Dependencies - Updated Credfeto.Enumeration to 1.2.142.1836
- Dependencies - Updated Credfeto.Version.Information.Generator to 1.0.124.1183
- Dependencies - Updated FunFair.CodeAnalysis to 7.1.42.1940
- Dependencies - Updated Meziantou.Analyzer to 3.0.74
- Dependencies - Updated SonarAnalyzer.CSharp to 10.25.0.139117
- Dependencies - Updated Credfeto.Date to 1.1.151.1695
- Dependencies - Updated Credfeto.Docker.HealthCheck.Http.Client to 0.0.64.749
- Dependencies - Updated FunFair.Test.Common to 6.2.23.2204
- Dependencies - Updated FunFair.Test.Source.Generator to 6.2.23.2204

## [0.0.112] - 2026-04-30
### Changed
- Dependencies - Updated Credfeto.Enumeration to 1.2.141.1822
- Dependencies - Updated Credfeto.Version.Information.Generator to 1.0.123.1157
- Dependencies - Updated FunFair.CodeAnalysis to 7.1.39.1841
- Dependencies - Updated Meziantou.Analyzer to 3.0.54
- Dependencies - Updated SonarAnalyzer.CSharp to 10.24.0.138807
- Dependencies - Updated Microsoft.Extensions to 10.0.7

## [0.0.111] - 2026-04-24
### Changed
- Dependencies - Updated Meziantou.Analyzer to 3.0.50
- Dependencies - Updated Philips.CodeAnalysis.DuplicateCodeAnalyzer to 2.0.0
- Dependencies - Updated Philips.CodeAnalysis.MaintainabilityAnalyzers to 2.0.0
- Dependencies - Updated Credfeto.Date to 1.1.150.1668
- Dependencies - Updated Credfeto.Docker.HealthCheck.Http.Client to 0.0.63.716
- Dependencies - Updated Microsoft.Extensions to 10.0.6

## [0.0.110] - 2026-04-14
### Changed
- Dependencies - Updated Credfeto.Enumeration to 1.2.140.1751
- Dependencies - Updated Credfeto.Version.Information.Generator to 1.0.121.1094
- Dependencies - Updated Figgle to 0.6.6
- Dependencies - Updated FunFair.CodeAnalysis to 7.1.36.1750
- Dependencies - Updated Meziantou.Analyzer to 3.0.46
- Dependencies - Updated Philips.CodeAnalysis.DuplicateCodeAnalyzer to 1.11.1
- Dependencies - Updated Philips.CodeAnalysis.MaintainabilityAnalyzers to 1.11.0
- Dependencies - Updated SonarAnalyzer.CSharp to 10.23.0.137933
- Dependencies - Updated Credfeto.Date to 1.1.148.1619
- Dependencies - Updated FunFair.Test.Common to 6.2.19.2017
- Dependencies - Updated FunFair.Test.Source.Generator to 6.2.19.2017
- Dependencies - Updated Microsoft.Extensions to 10.0.5

## [0.0.109] - 2026-03-14
### Changed
- SDK - Updated DotNet SDK to 10.0.200

## [0.0.108] - 2026-03-04
### Changed
- Dependencies - Updated Credfeto.Enumeration to 1.2.137.1722
- Dependencies - Updated Credfeto.Version.Information.Generator to 1.0.120.1088
- Dependencies - Updated Meziantou.Analyzer to 3.0.15
- Dependencies - Updated Credfeto.Date to 1.1.146.1588
- Dependencies - Updated Credfeto.Docker.HealthCheck.Http.Client to 0.0.61.659
- Dependencies - Updated FunFair.Test.Common to 6.2.17.1982
- Dependencies - Updated FunFair.Test.Source.Generator to 6.2.17.1982

## [0.0.107] - 2026-02-22
### Changed
- Dependencies - Updated AsyncFixer to 2.1.0
- Dependencies - Updated Credfeto.Enumeration to 1.2.135.1701
- Dependencies - Updated Credfeto.Version.Information.Generator to 1.0.119.1070
- Dependencies - Updated FunFair.CodeAnalysis to 7.1.32.1699
- Dependencies - Updated Meziantou.Analyzer to 2.0.299
- Dependencies - Updated Microsoft.Sbom.Targets to 4.1.5
- Dependencies - Updated Roslynator.Analyzers to 4.15.0
- Dependencies - Updated SonarAnalyzer.CSharp to 10.19.0.132793
- Dependencies - Updated xunit.analyzers to 1.27.0
- Dependencies - Updated xunit.v3 to 3.2.2
- Dependencies - Updated Credfeto.Date to 1.1.145.1569
- Dependencies - Updated Credfeto.Docker.HealthCheck.Http.Client to 0.0.60.641
- Dependencies - Updated FunFair.Test.Common to 6.2.16.1963
- Dependencies - Updated FunFair.Test.Source.Generator to 6.2.16.1963
- Dependencies - Updated Microsoft.Extensions to 10.0.3
- Dependencies - Updated Serilog.Extensions.Logging to 10.0.0
- Dependencies - Updated Serilog to 4.3.1
- SDK - Updated DotNet SDK to 10.0.103

## [0.0.106] - 2026-01-20
### Changed
- SDK - Updated DotNet SDK to 10.0.102

## [0.0.105] - 2025-12-16
### Changed
- Dependencies - Updated FunFair.Test.Common to 6.2.8.1869
- SDK - Updated DotNet SDK to 10.0.101

## [0.0.104] - 2025-11-26
### Changed
- Dependencies - Updated Credfeto.Enumeration to 1.2.132.1532
- Dependencies - Updated Credfeto.Version.Information.Generator to 1.0.117.912
- Dependencies - Updated FunFair.CodeAnalysis to 7.1.27.1625
- Dependencies - Updated Meziantou.Analyzer to 2.0.254
- Dependencies - Updated Credfeto.Date to 1.1.141.1403
- Dependencies - Updated Credfeto.Docker.HealthCheck.Http.Client to 0.0.57.485

## [0.0.103] - 2025-11-20
### Changed
- Dependencies - Updated FunFair.Test.Common to 6.2.5.1856
- Dependencies - Updated Microsoft.Extensions to 10.0.0
- Dependencies - Updated Serilog.Sinks.Console to 6.1.1

## [0.0.102] - 2025-11-20
### Changed
- Dependencies - Updated Credfeto.Enumeration to 1.2.131.1523
- Dependencies - Updated Credfeto.Version.Information.Generator to 1.0.116.900
- Dependencies - Updated FunFair.CodeAnalysis to 7.1.26.1607
- Dependencies - Updated Meziantou.Analyzer to 2.0.253
- Dependencies - Updated Microsoft.Sbom.Targets to 4.1.3
- Dependencies - Updated Credfeto.Date to 1.1.139.1389
- Dependencies - Updated Credfeto.Docker.HealthCheck.Http.Client to 0.0.56.476

## [0.0.101] - 2025-11-13
### Changed
- SDK - Updated DotNet SDK to 10.0.100

## [0.0.100] - 2025-10-26
### Changed
- Dependencies - Updated Credfeto.Enumeration to 1.2.129.1430
- Dependencies - Updated Credfeto.Version.Information.Generator to 1.0.115.836
- Dependencies - Updated FunFair.CodeAnalysis to 7.1.25.1550
- Dependencies - Updated Meziantou.Analyzer to 2.0.229
- Dependencies - Updated Microsoft.Sbom.Targets to 4.1.2
- Dependencies - Updated Philips.CodeAnalysis.MaintainabilityAnalyzers to 1.9.1
- Dependencies - Updated Roslynator.Analyzers to 4.14.1
- Dependencies - Updated xunit.analyzers to 1.24.0
- Dependencies - Updated xunit.v3 to 3.1.0
- Dependencies - Updated Credfeto.Date to 1.1.138.1330
- Dependencies - Updated Credfeto.Docker.HealthCheck.Http.Client to 0.0.53.355

## [0.0.99] - 2025-10-15
### Changed
- SDK - Updated DotNet SDK to 9.0.305
- Dotnet 10.0

## [0.0.98] - 2025-08-12
### Changed
- Dependencies - Updated Credfeto.Version.Information.Generator to 1.0.113.784
- Dependencies - Updated FunFair.CodeAnalysis to 7.1.21.1364
- Dependencies - Updated FunFair.Test.Common to 6.1.285.1620
- Dependencies - Updated Credfeto.Date to 1.1.137.1283

## [0.0.97] - 2025-08-11
### Changed
- Dependencies - Updated Credfeto.Enumeration to 1.2.127.1366
- Dependencies - Updated Credfeto.Date to 1.1.136.1279

## [0.0.96] - 2025-08-11
### Changed
- Dependencies - Updated Credfeto.Docker.HealthCheck.Http.Client to 0.0.52.345
- Dependencies - Updated Credfeto.Enumeration to 1.2.126.1361
- Dependencies - Updated FunFair.Test.Common to 6.1.284.1617
- Dependencies - Updated Credfeto.Version.Information.Generator to 1.0.112.779
- Dependencies - Updated FunFair.CodeAnalysis to 7.1.20.1362

## [0.0.95] - 2025-08-10
### Changed
- SDK - Updated DotNet SDK to 9.0.304
- Dependencies - Updated FunFair.Test.Common to 6.1.282.1603
- Dependencies - Updated Credfeto.Enumeration to 1.2.125.1355
- Dependencies - Updated FunFair.CodeAnalysis to 7.1.18.1350
- Dependencies - Updated Philips.CodeAnalysis.MaintainabilityAnalyzers to 1.7.0
- Dependencies - Updated Credfeto.Date to 1.1.135.1271

## [0.0.94] - 2025-08-08
### Changed
- Dependencies - Updated Credfeto.Enumeration to 1.2.123.1345
- Dependencies - Updated FunFair.CodeAnalysis to 7.1.16.1341
- Dependencies - Updated Credfeto.Date to 1.1.134.1263
- Dependencies - Updated Credfeto.Version.Information.Generator to 1.0.110.765
- Dependencies - Updated Meziantou.Analyzer to 2.0.212
- Dependencies - Updated Credfeto.Docker.HealthCheck.Http.Client to 0.0.51.334

## [0.0.93] - 2025-08-07
### Changed
- Dependencies - Updated FunFair.CodeAnalysis to 7.1.15.1339
- Dependencies - Updated Credfeto.Date to 1.1.133.1257
- Dependencies - Updated FunFair.Test.Common to 6.1.281.1593
- Dependencies - Updated Credfeto.Version.Information.Generator to 1.0.109.760
- Dependencies - Updated Credfeto.Docker.HealthCheck.Http.Client to 0.0.50.329

## [0.0.92] - 2025-08-07
### Changed
- Dependencies - Updated Credfeto.Enumeration to 1.2.122.1340
- Dependencies - Updated Credfeto.Date to 1.1.132.1254
- Dependencies - Updated Meziantou.Analyzer to 2.0.211

## [0.0.91] - 2025-08-06
### Changed
- Dependencies - Updated Credfeto.Version.Information.Generator to 1.0.108.756
- Dependencies - Updated Credfeto.Docker.HealthCheck.Http.Client to 0.0.49.325
- Dependencies - Updated FunFair.CodeAnalysis to 7.1.14.1336

## [0.0.90] - 2025-08-06
### Changed
- Separate folder for json
- using IOptions for configuration
- SDK - Updated DotNet SDK to 9.0.303
- Dependencies - Updated FunFair.CodeAnalysis to 7.1.13.1330
- Dependencies - Updated Meziantou.Analyzer to 2.0.210
- Dependencies - Updated Microsoft.Sbom.Targets to 4.1.0
- Dependencies - Updated Philips.CodeAnalysis.DuplicateCodeAnalyzer to 1.6.4
- Dependencies - Updated Philips.CodeAnalysis.MaintainabilityAnalyzers to 1.6.4
- Dependencies - Updated Roslynator.Analyzers to 4.14.0
- Dependencies - Updated SonarAnalyzer.CSharp to 10.15.0.120848
- Dependencies - Updated Credfeto.Enumeration to 1.2.121.1337
- Dependencies - Updated xunit.analyzers to 1.23.0
- Dependencies - Updated xunit.v3 to 3.0.0
- Dependencies - Updated Credfeto.Date to 1.1.131.1251
- Dependencies - Updated FunFair.Test.Common to 6.1.280.1580
- Dependencies - Updated Microsoft.Extensions to 9.0.8

## [0.0.89] - 2025-06-23
### Changed
- Dependencies - Updated FunFair.CodeAnalysis to 7.1.6.1242
- Dependencies - Updated Credfeto.Date to 1.1.130.1175
- Dependencies - Updated Credfeto.Extensions.Linq to 1.0.129.1055
- Dependencies - Updated Credfeto.Version.Information.Generator to 1.0.107.685
- Dependencies - Updated Credfeto.Docker.HealthCheck.Http.Client to 0.0.48.254
- Dependencies - Updated FunFair.Test.Common to 6.1.274.1486

## [0.0.88] - 2025-06-22
### Changed
- Dependencies - Updated Credfeto.Docker.HealthCheck.Http.Client to 0.0.47.251
- Dependencies - Updated Credfeto.Enumeration to 1.2.119.1263

## [0.0.87] - 2025-06-22
### Changed
- Dependencies - Updated Credfeto.Enumeration to 1.2.118.1259
- Dependencies - Updated FunFair.CodeAnalysis to 7.1.5.1240
- Dependencies - Updated Credfeto.Date to 1.1.129.1171
- Dependencies - Updated FunFair.Test.Common to 6.1.273.1481
- Dependencies - Updated Credfeto.Version.Information.Generator to 1.0.106.680
- Dependencies - Updated Credfeto.Extensions.Linq to 1.0.128.1050

## [0.0.85] - 2025-06-21
### Changed
- Dependencies - Updated Credfeto.Enumeration to 1.2.117.1255
- Dependencies - Updated FunFair.CodeAnalysis to 7.1.4.1237
- Dependencies - Updated Credfeto.Date to 1.1.128.1167
- Dependencies - Updated FunFair.Test.Common to 6.1.272.1478
- Dependencies - Updated Credfeto.Version.Information.Generator to 1.0.105.676
- Dependencies - Updated Credfeto.Docker.HealthCheck.Http.Client to 0.0.46.245
- Dependencies - Updated Credfeto.Extensions.Linq to 1.0.127.1046

## [0.0.84] - 2025-06-21
### Changed
- Dependencies - Updated Credfeto.Enumeration to 1.2.116.1247
- Dependencies - Updated FunFair.CodeAnalysis to 7.1.3.1234
- Dependencies - Updated FunFair.Test.Common to 6.1.271.1475
- Dependencies - Updated Credfeto.Date to 1.1.127.1165
- Dependencies - Updated Credfeto.Extensions.Linq to 1.0.126.1044
- Dependencies - Updated Credfeto.Version.Information.Generator to 1.0.104.674
- Dependencies - Updated Credfeto.Docker.HealthCheck.Http.Client to 0.0.45.243

## [0.0.83] - 2025-06-19
### Changed
- Dependencies - Updated FunFair.CodeAnalysis to 7.1.2.1228
- Dependencies - Updated Credfeto.Date to 1.1.126.1154
- Dependencies - Updated Credfeto.Version.Information.Generator to 1.0.103.663
- Dependencies - Updated Credfeto.Docker.HealthCheck.Http.Client to 0.0.44.233
- Dependencies - Updated Credfeto.Extensions.Linq to 1.0.125.1033

## [0.0.82] - 2025-06-19
### Changed
- Dependencies - Updated Credfeto.Enumeration to 1.2.115.1242

## [0.0.81] - 2025-06-18
### Changed
- Dependencies - Updated Credfeto.Version.Information.Generator to 1.0.102.657
- Dependencies - Updated FunFair.CodeAnalysis to 7.1.1.1215
- Dependencies - Updated SonarAnalyzer.CSharp to 10.12.0.118525
- Dependencies - Updated Credfeto.Docker.HealthCheck.Http.Client to 0.0.43.227
- Dependencies - Updated Credfeto.Extensions.Linq to 1.0.124.1027
- Dependencies - Updated FunFair.Test.Common to 6.1.269.1462

## [0.0.80] - 2025-06-17
### Changed
- Dependencies - Updated Credfeto.Enumeration to 1.2.114.1235
- Dependencies - Updated Credfeto.Date to 1.1.125.1148

## [0.0.79] - 2025-06-16
### Changed
- Dependencies - Updated Credfeto.Version.Information.Generator to 1.0.101.652
- Dependencies - Updated Credfeto.Date to 1.1.124.1144
- Dependencies - Updated Credfeto.Extensions.Linq to 1.0.123.1022
- Dependencies - Updated Credfeto.Docker.HealthCheck.Http.Client to 0.0.42.223
- Dependencies - Updated Meziantou.Analyzer to 2.0.202

## [0.0.78] - 2025-06-13
### Changed
- Dependencies - Updated Credfeto.Enumeration to 1.2.113.1231

## [0.0.77] - 2025-06-13
### Changed
- Dependencies - Updated Credfeto.Version.Information.Generator to 1.0.100.650
- Dependencies - Updated Credfeto.Docker.HealthCheck.Http.Client to 0.0.41.221
- Dependencies - Updated Credfeto.Date to 1.1.123.1142
- Dependencies - Updated Credfeto.Extensions.Linq to 1.0.122.1020

## [0.0.76] - 2025-06-13
### Changed
- Dependencies - Updated Credfeto.Version.Information.Generator to 1.0.99.647
- Dependencies - Updated Credfeto.Docker.HealthCheck.Http.Client to 0.0.40.218
- SDK - Updated DotNet SDK to 9.0.301
- Dependencies - Updated Credfeto.Enumeration to 1.2.112.1229
- Dependencies - Updated Credfeto.Date to 1.1.122.1140
- Dependencies - Updated Credfeto.Extensions.Linq to 1.0.121.1018

## [0.0.75] - 2025-06-11
### Changed
- Dependencies - Updated Credfeto.Extensions.Linq to 1.0.119.1011
- Dependencies - Updated Credfeto.Version.Information.Generator to 1.0.98.642
- Dependencies - Updated Credfeto.Docker.HealthCheck.Http.Client to 0.0.39.213

## [0.0.74] - 2025-06-11
### Changed
- Dependencies - Updated Credfeto.Date to 1.1.120.1127

## [0.0.73] - 2025-06-11
### Changed
- Dependencies - Updated Credfeto.Enumeration to 1.2.110.1215
- Dependencies - Updated Microsoft.Extensions to 9.0.6

## [0.0.72] - 2025-06-10
### Changed
- Dependencies - Updated Credfeto.Date to 1.1.119.1124
- Dependencies - Updated Credfeto.Extensions.Linq to 1.0.118.1003
- Dependencies - Updated Credfeto.Version.Information.Generator to 1.0.97.634
- Dependencies - Updated Credfeto.Docker.HealthCheck.Http.Client to 0.0.38.205

## [0.0.71] - 2025-06-10
### Changed
- Dependencies - Updated Credfeto.Extensions.Linq to 1.0.117.1001
- Dependencies - Updated Credfeto.Enumeration to 1.2.109.1213

## [0.0.70] - 2025-06-09
### Changed
- Dependencies - Updated Credfeto.Date to 1.1.118.1122
- Dependencies - Updated Credfeto.Version.Information.Generator to 1.0.96.632
- Dependencies - Updated Credfeto.Docker.HealthCheck.Http.Client to 0.0.37.203

## [0.0.69] - 2025-06-09
### Changed
- Dependencies - Updated Credfeto.Enumeration to 1.2.108.1210

## [0.0.68] - 2025-06-09
### Changed
- Dependencies - Updated Credfeto.Enumeration to 1.2.107.1208
- Dependencies - Updated Credfeto.Date to 1.1.117.1120
- Dependencies - Updated Credfeto.Extensions.Linq to 1.0.116.998
- Dependencies - Updated Credfeto.Version.Information.Generator to 1.0.95.630
- Dependencies - Updated Credfeto.Docker.HealthCheck.Http.Client to 0.0.36.201

## [0.0.66] - 2025-06-08
### Changed
- Dependencies - Updated Credfeto.Extensions.Linq to 1.0.115.996
- Dependencies - Updated Credfeto.Version.Information.Generator to 1.0.94.628
- Dependencies - Updated Credfeto.Docker.HealthCheck.Http.Client to 0.0.35.199

## [0.0.65] - 2025-06-08
### Changed
- Dependencies - Updated Credfeto.Enumeration to 1.2.106.1206

## [0.0.64] - 2025-06-07
### Changed
- Dependencies - Updated SonarAnalyzer.CSharp to 10.11.0.117924
- Dependencies - Updated Credfeto.Enumeration to 1.2.105.1202
- Dependencies - Updated Credfeto.Date to 1.1.115.1114
- Dependencies - Updated Credfeto.Extensions.Linq to 1.0.114.992
- Dependencies - Updated Credfeto.Version.Information.Generator to 1.0.93.624
- Dependencies - Updated Credfeto.Docker.HealthCheck.Http.Client to 0.0.34.195
- Dependencies - Updated xunit.analyzers to 1.22.0
- Dependencies - Updated xunit.v3 to 2.0.3

## [0.0.63] - 2025-06-05
### Changed
- Dependencies - Updated Credfeto.Enumeration to 1.2.104.1195
- Dependencies - Updated Credfeto.Date to 1.1.114.1107
- Dependencies - Updated Credfeto.Extensions.Linq to 1.0.113.985
- Dependencies - Updated Credfeto.Version.Information.Generator to 1.0.92.617
- Dependencies - Updated Credfeto.Docker.HealthCheck.Http.Client to 0.0.33.188

## [0.0.62] - 2025-06-05
### Changed
- Dependencies - Updated Credfeto.Date to 1.1.113.1105
- Dependencies - Updated Credfeto.Extensions.Linq to 1.0.112.983
- Dependencies - Updated Credfeto.Version.Information.Generator to 1.0.91.615
- Dependencies - Updated Credfeto.Docker.HealthCheck.Http.Client to 0.0.32.186

## [0.0.61] - 2025-06-04
### Changed
- Dependencies - Updated Credfeto.Enumeration to 1.2.103.1193

## [0.0.60] - 2025-06-04
### Changed
- Dependencies - Updated Credfeto.Version.Information.Generator to 1.0.90.612
- Dependencies - Updated Credfeto.Date to 1.1.112.1102
- Dependencies - Updated Credfeto.Docker.HealthCheck.Http.Client to 0.0.31.183
- Dependencies - Updated Credfeto.Extensions.Linq to 1.0.111.980

## [0.0.59] - 2025-06-03
### Changed
- Dependencies - Updated Credfeto.Enumeration to 1.2.102.1190

## [0.0.58] - 2025-06-03
### Changed
- Dependencies - Updated Credfeto.Date to 1.1.111.1100
- Dependencies - Updated Credfeto.Extensions.Linq to 1.0.110.978
- Dependencies - Updated Credfeto.Version.Information.Generator to 1.0.89.610
- Dependencies - Updated Credfeto.Docker.HealthCheck.Http.Client to 0.0.30.181

## [0.0.57] - 2025-06-02
### Changed
- Dependencies - Updated Serilog.Extensions.Logging to 9.0.2
- Dependencies - Updated Credfeto.Enumeration to 1.2.101.1187

## [0.0.56] - 2025-06-01
### Changed
- Dependencies - Updated Credfeto.Date to 1.1.110.1093
- Dependencies - Updated Credfeto.Extensions.Linq to 1.0.109.971
- Dependencies - Updated Credfeto.Version.Information.Generator to 1.0.88.603
- Dependencies - Updated Credfeto.Docker.HealthCheck.Http.Client to 0.0.29.174

## [0.0.55] - 2025-06-01
### Changed
- Dependencies - Updated Credfeto.Enumeration to 1.2.100.1181

## [0.0.54] - 2025-06-01
### Changed
- Dependencies - Updated Credfeto.Version.Information.Generator to 1.0.87.601
- Dependencies - Updated Credfeto.Date to 1.1.109.1091
- Dependencies - Updated Credfeto.Extensions.Linq to 1.0.108.969
- Dependencies - Updated Credfeto.Docker.HealthCheck.Http.Client to 0.0.28.172

## [0.0.53] - 2025-05-31
### Changed
- Dependencies - Updated Credfeto.Enumeration to 1.2.99.1179

## [0.0.52] - 2025-05-31
### Changed
- Dependencies - Updated Credfeto.Date to 1.1.108.1089
- Dependencies - Updated Credfeto.Extensions.Linq to 1.0.107.967
- Dependencies - Updated Credfeto.Version.Information.Generator to 1.0.86.599
- Dependencies - Updated Credfeto.Docker.HealthCheck.Http.Client to 0.0.27.170

## [0.0.51] - 2025-05-31
### Changed
- Dependencies - Updated Credfeto.Enumeration to 1.2.98.1177

## [0.0.50] - 2025-05-30
### Changed
- Dependencies - Updated Credfeto.Date to 1.1.107.1087
- Dependencies - Updated Credfeto.Extensions.Linq to 1.0.106.965
- Dependencies - Updated Credfeto.Version.Information.Generator to 1.0.85.597
- Dependencies - Updated Credfeto.Docker.HealthCheck.Http.Client to 0.0.26.168

## [0.0.49] - 2025-05-30
### Changed
- Dependencies - Updated Credfeto.Enumeration to 1.2.97.1173

## [0.0.48] - 2025-05-29
### Changed
- Dependencies - Updated Credfeto.Date to 1.1.106.1083
- Dependencies - Updated Credfeto.Extensions.Linq to 1.0.105.961
- Dependencies - Updated Credfeto.Version.Information.Generator to 1.0.84.593
- Dependencies - Updated Credfeto.Docker.HealthCheck.Http.Client to 0.0.25.164

## [0.0.47] - 2025-05-29
### Changed
- Dependencies - Updated Credfeto.Enumeration to 1.2.96.1171

## [0.0.46] - 2025-05-28
### Changed
- Dependencies - Updated Credfeto.Date to 1.1.105.1081
- Dependencies - Updated Credfeto.Extensions.Linq to 1.0.104.959
- Dependencies - Updated Credfeto.Version.Information.Generator to 1.0.83.591
- Dependencies - Updated Credfeto.Docker.HealthCheck.Http.Client to 0.0.24.162

## [0.0.45] - 2025-05-28
### Changed
- Dependencies - Updated Credfeto.Enumeration to 1.2.95.1168

## [0.0.44] - 2025-05-27
### Changed
- Dependencies - Updated Credfeto.Date to 1.1.104.1078
- Dependencies - Updated Credfeto.Extensions.Linq to 1.0.103.956
- Dependencies - Updated Credfeto.Version.Information.Generator to 1.0.82.588
- Dependencies - Updated Credfeto.Docker.HealthCheck.Http.Client to 0.0.23.159

## [0.0.43] - 2025-05-27
### Changed
- Dependencies - Updated Credfeto.Enumeration to 1.2.94.1165

## [0.0.42] - 2025-05-26
### Changed
- Dependencies - Updated Credfeto.Date to 1.1.103.1075
- Dependencies - Updated Credfeto.Extensions.Linq to 1.0.102.953
- Dependencies - Updated Credfeto.Version.Information.Generator to 1.0.81.585
- Dependencies - Updated Credfeto.Docker.HealthCheck.Http.Client to 0.0.22.156

## [0.0.41] - 2025-05-26
### Changed
- Dependencies - Updated Credfeto.Enumeration to 1.2.93.1163

## [0.0.40] - 2025-05-25
### Changed
- Dependencies - Updated Credfeto.Date to 1.1.102.1073
- Dependencies - Updated Credfeto.Extensions.Linq to 1.0.101.951
- Dependencies - Updated Credfeto.Version.Information.Generator to 1.0.80.583
- Dependencies - Updated Credfeto.Docker.HealthCheck.Http.Client to 0.0.21.154

## [0.0.39] - 2025-05-25
### Changed
- Dependencies - Updated Credfeto.Enumeration to 1.2.92.1161

## [0.0.38] - 2025-05-25
### Changed
- Dependencies - Updated Credfeto.Version.Information.Generator to 1.0.79.581
- Dependencies - Updated Credfeto.Date to 1.1.101.1071
- Dependencies - Updated Credfeto.Extensions.Linq to 1.0.100.949
- Dependencies - Updated Credfeto.Docker.HealthCheck.Http.Client to 0.0.20.152

## [0.0.37] - 2025-05-24
### Changed
- Dependencies - Updated Credfeto.Enumeration to 1.2.91.1159

## [0.0.36] - 2025-05-24
### Changed
- Dependencies - Updated Credfeto.Date to 1.1.100.1069
- Dependencies - Updated Credfeto.Extensions.Linq to 1.0.99.947
- Dependencies - Updated Credfeto.Version.Information.Generator to 1.0.78.579
- Dependencies - Updated Credfeto.Docker.HealthCheck.Http.Client to 0.0.19.150

## [0.0.35] - 2025-05-24
### Changed
- Dependencies - Updated Credfeto.Enumeration to 1.2.90.1157

## [0.0.34] - 2025-05-23
### Changed
- Dependencies - Updated Credfeto.Date to 1.1.99.1067
- Dependencies - Updated Credfeto.Extensions.Linq to 1.0.98.945
- Dependencies - Updated Credfeto.Version.Information.Generator to 1.0.77.577
- Dependencies - Updated Credfeto.Docker.HealthCheck.Http.Client to 0.0.18.148

## [0.0.33] - 2025-05-23
### Changed
- Dependencies - Updated Credfeto.Enumeration to 1.2.89.1151

## [0.0.32] - 2025-05-22
### Changed
- Dependencies - Updated Credfeto.Date to 1.1.98.1063
- Dependencies - Updated Credfeto.Extensions.Linq to 1.0.97.938
- Dependencies - Updated Credfeto.Version.Information.Generator to 1.0.76.571
- Dependencies - Updated Credfeto.Docker.HealthCheck.Http.Client to 0.0.17.144

## [0.0.31] - 2025-05-21
### Changed
- Dependencies - Updated Credfeto.Enumeration to 1.2.88.1149

## [0.0.30] - 2025-05-21
### Changed
- Dependencies - Updated SonarAnalyzer.CSharp to 10.10.0.116381
- Dependencies - Updated Credfeto.Date to 1.1.97.1054
- Dependencies - Updated Credfeto.Extensions.Linq to 1.0.96.931
- Dependencies - Updated Credfeto.Version.Information.Generator to 1.0.75.564
- Dependencies - Updated Credfeto.Docker.HealthCheck.Http.Client to 0.0.16.137

## [0.0.29] - 2025-05-19
### Changed
- Dependencies - Updated Serilog to 4.3.0
- Dependencies - Updated Credfeto.Enumeration to 1.2.87.1134

## [0.0.28] - 2025-05-18
### Changed
- Dependencies - Updated Credfeto.Enumeration to 1.2.86.1132
- Dependencies - Updated Credfeto.Date to 1.1.95.1046
- Dependencies - Updated Credfeto.Extensions.Linq to 1.0.95.921
- Dependencies - Updated Credfeto.Version.Information.Generator to 1.0.74.557
- Dependencies - Updated Credfeto.Docker.HealthCheck.Http.Client to 0.0.15.130

## [0.0.27] - 2025-05-18
### Changed
- Dependencies - Updated Credfeto.Enumeration to 1.2.85.1130
- Dependencies - Updated Credfeto.Date to 1.1.94.1044
- Dependencies - Updated Credfeto.Extensions.Linq to 1.0.94.919
- Dependencies - Updated Credfeto.Version.Information.Generator to 1.0.73.555
- Dependencies - Updated Credfeto.Docker.HealthCheck.Http.Client to 0.0.14.128

## [0.0.26] - 2025-05-17
### Changed
- Dependencies - Updated Credfeto.Date to 1.1.93.1042
- Dependencies - Updated Credfeto.Extensions.Linq to 1.0.93.917
- Dependencies - Updated Credfeto.Version.Information.Generator to 1.0.72.553
- Dependencies - Updated Credfeto.Docker.HealthCheck.Http.Client to 0.0.13.126

## [0.0.25] - 2025-05-17
### Changed
- Dependencies - Updated Credfeto.Enumeration to 1.2.84.1127
- Dependencies - Updated Microsoft.Sbom.Targets to 4.0.3

## [0.0.24] - 2025-05-16
### Changed
- Dependencies - Updated Credfeto.Enumeration to 1.2.83.1123
- Dependencies - Updated Credfeto.Date to 1.1.92.1039
- Dependencies - Updated Credfeto.Extensions.Linq to 1.0.92.914
- Dependencies - Updated Credfeto.Docker.HealthCheck.Http.Client to 0.0.12.123
- Dependencies - Updated Credfeto.Version.Information.Generator to 1.0.71.550

## [0.0.23] - 2025-05-15
### Changed
- Dependencies - Updated Credfeto.Extensions.Linq to 1.0.91.911
- Dependencies - Updated Credfeto.Docker.HealthCheck.Http.Client to 0.0.11.120

## [0.0.22] - 2025-05-15
### Changed
- SDK - Updated DotNet SDK to 9.0.300
- Dependencies - Updated Microsoft.VisualStudio.Threading.Analyzers to 17.14.15
- Dependencies - Updated Credfeto.Enumeration to 1.2.82.1120
- Dependencies - Updated Credfeto.Date to 1.1.90.1034

## [0.0.21] - 2025-05-14
### Changed
- Dependencies - Updated Nullable.Extended.Analyzer to 1.15.6581
- Dependencies - Updated SonarAnalyzer.CSharp to 10.9.0.115408
- Passed client user agent through
- Dependencies - Updated Meziantou.Analyzer to 2.0.201
- Dependencies - Updated xunit.v3 to 2.0.2
- Dependencies - Updated FunFair.CodeAnalysis to 7.1.0.1124
- Dependencies - Updated Microsoft.Sbom.Targets to 4.0.2
- Dependencies - Updated Microsoft.Extensions to 9.0.5
- Dependencies - Updated Credfeto.Date to 1.1.89.1028

## [0.0.20] - 2025-04-28
### Changed
- Dependencies - Updated Credfeto.Enumeration to 1.2.81.1087

## [0.0.19] - 2025-04-28
### Changed
- Dependencies - Updated Credfeto.Date to 1.1.87.1001
- Dependencies - Updated Credfeto.Extensions.Linq to 1.0.89.879
- Dependencies - Updated Credfeto.Version.Information.Generator to 1.0.68.513
- Dependencies - Updated Credfeto.Docker.HealthCheck.Http.Client to 0.0.9.88

## [0.0.18] - 2025-04-27
### Changed
- Dependencies - Updated Credfeto.Enumeration to 1.2.80.1084

## [0.0.17] - 2025-04-27
### Changed
- Dependencies - Updated Meziantou.Analyzer to 2.0.199
- Dependencies - Updated Credfeto.Version.Information.Generator to 1.0.67.507
- Dependencies - Updated Credfeto.Docker.HealthCheck.Http.Client to 0.0.8.84
- Dependencies - Updated Credfeto.Date to 1.1.86.998
- Dependencies - Updated Credfeto.Extensions.Linq to 1.0.88.876

## [0.0.16] - 2025-04-25
### Changed
- Dependencies - Updated Credfeto.Enumeration to 1.2.79.1071
- Dependencies - Updated Credfeto.Version.Information.Generator to 1.0.66.501
- Dependencies - Updated Credfeto.Docker.HealthCheck.Http.Client to 0.0.7.75

## [0.0.15] - 2025-04-25
### Changed
- Dependencies - Updated Credfeto.Enumeration to 1.2.78.1065
- Dependencies - Updated Credfeto.Docker.HealthCheck.Http.Client to 0.0.6.69
- Dependencies - Updated Credfeto.Version.Information.Generator to 1.0.65.495
- Dependencies - Updated Credfeto.Date to 1.1.85.987
- Dependencies - Updated Credfeto.Extensions.Linq to 1.0.87.864
- Dependencies - Updated Meziantou.Analyzer to 2.0.198

## [0.0.14] - 2025-04-24
### Changed
- Dependencies - Updated Meziantou.Analyzer to 2.0.197
- Dependencies - Updated Credfeto.Docker.HealthCheck.Http.Client to 0.0.5.53
- Dependencies - Updated Credfeto.Enumeration to 1.2.77.1054
- Dependencies - Updated Credfeto.Date to 1.1.84.982
- Dependencies - Updated Credfeto.Version.Information.Generator to 1.0.64.491
- Dependencies - Updated CSharpier.MSBuild to 1.0.0
- Dependencies - Updated Credfeto.Extensions.Linq to 1.0.86.859

## [0.0.13] - 2025-04-19
### Changed
- Dependencies - Updated Credfeto.Enumeration to 1.2.75.1045
- Dependencies - Updated Credfeto.Version.Information.Generator to 1.0.61.476
- Dependencies - Updated FunFair.CodeAnalysis to 7.0.79.1041
- Dependencies - Updated Credfeto.Date to 1.1.81.967
- Dependencies - Updated Credfeto.Docker.HealthCheck.Http.Client to 0.0.4.50
- Dependencies - Updated Credfeto.Extensions.Linq to 1.0.83.845
- Dependencies - Updated FunFair.Test.Common to 6.1.268.1269

## [0.0.12] - 2025-04-16
### Changed
- Dependencies - Updated FunFair.CodeAnalysis to 7.0.78.1039
- Dependencies - Updated Credfeto.Enumeration to 1.2.74.1041
- Dependencies - Updated Credfeto.Version.Information.Generator to 1.0.60.472
- Dependencies - Updated Credfeto.Date to 1.1.80.963

## [0.0.11] - 2025-04-12
### Changed
- Dependencies - Updated FunFair.Test.Common to 6.1.267.1259
- Dependencies - Updated Credfeto.Version.Information.Generator to 1.0.59.468
- Dependencies - Updated Credfeto.Date to 1.1.79.959
- Dependencies - Updated Credfeto.Extensions.Linq to 1.0.82.838
- Dependencies - Updated Credfeto.Docker.HealthCheck.Http.Client to 0.0.3.44

## [0.0.10] - 2025-04-12
### Changed
- Dependencies - Updated Credfeto.Docker.HealthCheck.Http.Client to 0.0.2.41
- Dependencies - Updated Credfeto.Enumeration to 1.2.72.1035
- Dependencies - Updated Credfeto.Date to 1.1.78.956
- Dependencies - Updated Meziantou.Analyzer to 2.0.196

## [0.0.9] - 2025-04-10
### Changed
- Dependencies - Updated FunFair.CodeAnalysis to 7.0.76.1027
- Dependencies - Updated Credfeto.Extensions.Linq to 1.0.81.829
- Dependencies - Updated FunFair.Test.Common to 6.1.266.1250
- Dependencies - Updated Credfeto.Version.Information.Generator to 1.0.58.459

## [0.0.8] - 2025-04-09
### Changed
- Dependencies - Updated xunit.analyzers to 1.21.0
- Dependencies - Updated xunit.v3 to 2.0.1
- Dependencies - Updated SonarAnalyzer.CSharp to 10.8.0.113526
- Dependencies - Updated Microsoft.Extensions to 9.0.4
- SDK - Updated DotNet SDK to 9.0.203
- Dependencies - Updated Meziantou.Analyzer to 2.0.195

## [0.0.7] - 2025-03-25
### Changed
- Dependencies - Updated Serilog.Extensions.Logging to 9.0.1

## [0.0.6] - 2025-03-24
### Changed
- Dependencies - Updated Credfeto.Version.Information.Generator to 1.0.57.416
- Dependencies - Updated FunFair.CodeAnalysis to 7.0.74.984
- Dependencies - Updated Credfeto.Date to 1.1.77.912
- Dependencies - Updated Credfeto.Extensions.Linq to 1.0.80.786
- Dependencies - Updated FunFair.Test.Common to 6.1.265.1215

## [0.0.5] - 2025-03-24
### Changed
- Dependencies - Updated Roslynator.Analyzers to 4.13.0
- Dependencies - Updated FunFair.CodeAnalysis to 7.0.68.928
- SDK - Updated DotNet SDK to 9.0.202
- Dependencies - Updated Credfeto.Version.Information.Generator to 1.0.56.380
- Dependencies - Updated Meziantou.Analyzer to 2.0.189
- Dependencies - Updated Microsoft.VisualStudio.Threading.Analyzers to 17.13.61
- Dependencies - Updated SonarAnalyzer.CSharp to 10.7.0.110445
- Dependencies - Updated Microsoft.Extensions to 9.0.3
- Dependencies - Updated Credfeto.Enumeration to 1.2.71.984
- Dependencies - Updated Credfeto.Date to 1.1.76.906
- Dependencies - Updated Credfeto.Extensions.Linq to 1.0.79.780

## [0.0.4] - 2025-02-05
### Changed
- Dependencies - Updated Roslynator.Analyzers to 4.12.11
- Dependencies - Updated SonarAnalyzer.CSharp to 10.6.0.109712
- Dependencies - Updated FunFair.CodeAnalysis to 7.0.66.900
- Dependencies - Updated Credfeto.Date to 1.1.72.832
- Dependencies - Updated Credfeto.Extensions.Linq to 1.0.76.703
- Dependencies - Updated Credfeto.Version.Information.Generator to 1.0.52.332
- Dependencies - Updated Credfeto.Enumeration to 1.2.66.909

## [0.0.3] - 2025-01-22
### Changed
- Dependencies - Updated Credfeto.Enumeration to 1.2.57.857
- Dependencies - Updated Credfeto.Version.Information.Generator to 1.0.44.283
- Dependencies - Updated Credfeto.Date to 1.1.63.780
- Dependencies - Updated Credfeto.Extensions.Linq to 1.0.67.651
- Dependencies - Updated FunFair.CodeAnalysis to 7.0.59.864

## [0.0.2] - 2025-01-21
### Changed
- Dependencies - Updated FunFair.CodeAnalysis to 7.0.57.858
- Extracted classes for dealing with the specific nuget.org path and sleet paths
- Dependencies - Updated Credfeto.Enumeration to 1.2.55.854
- Dependencies - Updated Credfeto.Version.Information.Generator to 1.0.43.281
- Dependencies - Updated Credfeto.Date to 1.1.62.778
- Dependencies - Updated Credfeto.Extensions.Linq to 1.0.66.649
- Set cache headers for all expected responses

## [0.0.1] - 2025-01-18
### Added
- Initial version
### Changed
- SDK - Updated DotNet SDK to 9.0.102
- Dependencies - Updated Credfeto.Enumeration to 1.2.53.824
- Dependencies - Updated Meziantou.Analyzer to 2.0.186
- Dependencies - Updated SonarAnalyzer.CSharp to 10.5.0.109200
- Dependencies - Updated Microsoft.Extensions to 9.0.1
- Dependencies - Updated FunFair.CodeAnalysis to 7.0.56.855

## [0.0.0] - Project created