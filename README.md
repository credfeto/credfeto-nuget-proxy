# credfeto-nuget-proxy

Simple Caching NuGet proxy server

Caches packages rather than metadata, but returns the metadata with caching headers so that an downstream cache can cache the responses for a longer time.

Rewrites the urls in the metadata for upstream urls to point to the public name of the server.

## Configuration

### Version filtering

The proxy can hide package versions from the version listings it serves. Filtering is off by default, so every
response is passed through exactly as upstream sent it.

```json
{
  "Proxy": {
    "Filtering": {
      "IncludePreRelease": true,
      "MaxVersions": 0,
      "MinAge": "00:00:00",
      "MinAgeExempt": [],
      "HideVulnerable": false,
      "MinVulnerabilitySeverity": "Low"
    }
  }
}
```

| Setting                    | Default    | Meaning                                                                                                                                     |
|----------------------------|------------|---------------------------------------------------------------------------------------------------------------------------------------------|
| `IncludePreRelease`        | `true`     | When `false`, pre-release versions (such as `2.0.0-beta.1`) are removed from the listings.                                                  |
| `MaxVersions`              | `0`        | When greater than `0`, only the highest N versions (after the pre-release and age filtering) are kept. `0` keeps every version.             |
| `MinAge`                   | `00:00:00` | When greater than zero, versions published more recently than this are held back until they are old enough. `00:00:00` keeps every version. |
| `MinAgeExempt`             | `[]`       | Package IDs that `MinAge` does not apply to. `IncludePreRelease` and `MaxVersions` still apply to them.                                     |
| `HideVulnerable`           | `false`    | When `true`, a version with a known vulnerability is hidden if a newer version without one is available.                                    |
| `MinVulnerabilitySeverity` | `Low`      | The lowest advisory severity that counts as vulnerable: `Low`, `Moderate`, `High` or `Critical`.                                            |

`MinAge` is a .NET `TimeSpan`, written as `days.hours:minutes:seconds`. For example, `"7.00:00:00"` holds back any
version published in the last 7 days, giving the community time to spot a compromised or broken release before your
builds pick it up:

```json
{
  "Proxy": {
    "Filtering": {
      "MinAge": "7.00:00:00"
    }
  }
}
```

`MinAgeExempt` lists packages whose new versions are served at once, such as your own packages. Each entry is either
an exact package ID or a prefix ending in `*`, and matching ignores case. `"Credfeto.*"` exempts every package whose ID
starts with `Credfeto.`, but not a package called `Credfeto`. Only `MinAge` is lifted: an exempt package is still
filtered by `IncludePreRelease` and `MaxVersions`.

```json
{
  "Proxy": {
    "Filtering": {
      "MinAge": "7.00:00:00",
      "MinAgeExempt": ["Credfeto.*", "Newtonsoft.Json"]
    }
  }
}
```

`HideVulnerable` hides versions that have a known vulnerability, read from the `vulnerabilities` advisories upstream
gives each version in the registration listing. A version only counts as vulnerable when one of its advisories is at
or above `MinVulnerabilitySeverity`. A vulnerable version is hidden only when a newer version exists that is not
vulnerable, not a pre-release, listed, not deprecated and old enough for `MinAge`, so a client always has a safe version
to move to. When every version is vulnerable, or no newer safe version exists yet, the vulnerable versions stay listed,
so this setting never empties a listing.

```json
{
  "Proxy": {
    "Filtering": {
      "HideVulnerable": true,
      "MinVulnerabilitySeverity": "High"
    }
  }
}
```

A negative `MaxVersions` or `MinAge`, or a `MinVulnerabilitySeverity` that is not `Low`, `Moderate`, `High` or
`Critical`, stops the server from starting.

A version's age is measured from the `published` date upstream gives it in the registration listing, against the
proxy's clock when the listing is served. A version exactly `MinAge` old is served. A version with no readable
`published` date is kept. Held-back versions are logged, and appear in the listings once they are old enough, with no
restart needed.

Filtering applies to:

* The flat container version index (`.../flatcontainer/{id}/index.json`).
* The registration index (`.../registration*/{id}/index.json`). Every remaining page is returned with its versions
  inline, so a client reads the whole filtered listing in one request, and pages left with no versions are removed.
* Registration pages (`.../registration*/{id}/page/{lower}/{upper}.json`), for clients that ask for a page directly.

The flat container index carries no publish dates, so `MinAge` applies to it only when the upstream is nuget.org: the
proxy reads the package's ages from its nuget.org registration index (`/v3/registration5-gz-semver2/{id}/index.json`).
For any other upstream the flat container index is filtered by `IncludePreRelease` and `MaxVersions` only. If the ages
cannot be read, the flat container index is returned unfiltered and a warning is logged. `HideVulnerable` reads the
same registration index, so it also applies to the flat container index only when the upstream is nuget.org.

Filtered listings are cached by clients for `JsonMaxAgeSeconds`, the same as other metadata. Package downloads
(`.nupkg`), registration leaves and search results are not filtered, so a filtered-out version can still be
downloaded when it is asked for by its exact URL. If upstream returns a listing the proxy cannot read, the listing is
returned unfiltered and a warning is logged.

#### Restore consequences

A filtered-out version, including one held back by `MinAge`, no longer exists as far as NuGet restore is concerned:

* A minimum version reference (`Version="1.2.3"`) to a hidden version resolves to the next higher visible version and
  reports `NU1603`, which fails the restore in projects that treat warnings as errors. If no higher visible version
  exists, the restore fails with `NU1102`.
* An exact version reference (`Version="[1.2.3]"`) to a hidden version fails with `NU1102`.

A project that references a version newer than `MinAge` fails to restore until that version is old enough.

Raise `MaxVersions`, lower `MinAge`, add the package to `MinAgeExempt` or set `IncludePreRelease` to `true` if a
project needs a version that the filter hides.

### Served version statistics

The proxy records each package version it serves, and how many versions filtering removed from each package's
listings. Statistics are on by default.

```json
{
  "Proxy": {
    "Stats": {
      "Enabled": true,
      "Path": "/data/stats"
    }
  }
}
```

| Setting   | Default       | Meaning                                                                                                           |
|-----------|---------------|-------------------------------------------------------------------------------------------------------------------|
| `Enabled` | `true`        | When `false`, nothing is recorded and the `/stats` endpoint is not available.                                     |
| `Path`    | `/data/stats` | The folder holding `stats.json`. Mount it on a persistent volume so the statistics survive restarts and upgrades. |

`Path` must be set, and must not be the same as, inside, or contain the `Metadata` or `Packages` cache folders, so
clearing the caches never removes the statistics. A `Path` that breaks this rule stops the server from starting when
statistics are enabled.

The statistics are saved to `stats.json` every few seconds and when the server stops. The file is written to a temporary
file first and then renamed over the old one, so a crash part-way through a save never leaves a damaged file. The file
carries a schema version, and a file written by an earlier version of the proxy is upgraded in place when it is loaded.
If the folder cannot be read or written, the proxy keeps serving packages and logs a warning.

For each version served the proxy records:

* The number of downloads, and when it was first and last served.
* Whether the version is listed, deprecated or vulnerable (with the highest advisory severity). For a vulnerable
  version, whether another stable version with the same major version is available that is listed, not deprecated and
  not vulnerable. This status is read from the nuget.org registration index in the background, so it is only available
  when the upstream is nuget.org. It is refreshed daily, and every field is `null` until it has been read.

#### `/stats` endpoint

`GET /stats` returns the statistics as JSON. The response is never cached.

| Query parameter | Meaning                                                                                                   |
|-----------------|-----------------------------------------------------------------------------------------------------------|
| `vulnerable`    | `true` returns only versions known to be vulnerable. `false`, or leaving it out, returns every version.   |
| `days`          | Returns only versions served, and filter counts updated, in the last N days (`1` to `36500`).             |

Any other value for either parameter returns `400 Bad Request`. For example, `/stats?vulnerable=true&days=7` lists
the vulnerable versions served in the last week.

## Build Status

| Branch  | Status                                                                                                                                                                                                                                        |
|---------|-----------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------|
| main    | [![Build: Pre-Release](https://github.com/credfeto/credfeto-nuget-proxy/actions/workflows/build-and-publish-pre-release.yml/badge.svg)](https://github.com/credfeto/credfeto-nuget-proxy/actions/workflows/build-and-publish-pre-release.yml) |
| release | [![Build: Release](https://github.com/credfeto/credfeto-nuget-proxy/actions/workflows/build-and-publish-release.yml/badge.svg)](https://github.com/credfeto/credfeto-nuget-proxy/actions/workflows/build-and-publish-release.yml)             |

## Changelog

View [changelog](CHANGELOG.md)

## Contributors

<!-- ALL-CONTRIBUTORS-LIST:START - Do not remove or modify this section -->
<!-- prettier-ignore-start -->
<!-- markdownlint-disable -->

<!-- markdownlint-restore -->
<!-- prettier-ignore-end -->

<!-- ALL-CONTRIBUTORS-LIST:END -->
