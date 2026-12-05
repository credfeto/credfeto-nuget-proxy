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
      "MaxVersions": 0
    }
  }
}
```

| Setting             | Default | Meaning                                                                                                                  |
|---------------------|---------|--------------------------------------------------------------------------------------------------------------------------|
| `IncludePreRelease` | `true`  | When `false`, pre-release versions (such as `2.0.0-beta.1`) are removed from the listings.                               |
| `MaxVersions`       | `0`     | When greater than `0`, only the highest N versions (after any pre-release filtering) are kept. `0` keeps every version.  |

A negative `MaxVersions` stops the server from starting.

Filtering applies to:

* The flat container version index (`.../flatcontainer/{id}/index.json`).
* The registration index (`.../registration*/{id}/index.json`). Every remaining page is returned with its versions
  inline, so a client reads the whole filtered listing in one request, and pages left with no versions are removed.
* Registration pages (`.../registration*/{id}/page/{lower}/{upper}.json`), for clients that ask for a page directly.

Filtered listings are cached by clients for `JsonMaxAgeSeconds`, the same as other metadata. Package downloads
(`.nupkg`), registration leaves and search results are not filtered, so a filtered-out version can still be
downloaded when it is asked for by its exact URL. If upstream returns a listing the proxy cannot read, the listing is
returned unfiltered and a warning is logged.

#### Restore consequences

A filtered-out version no longer exists as far as NuGet restore is concerned:

* A minimum version reference (`Version="1.2.3"`) to a hidden version resolves to the next higher visible version and
  reports `NU1603`, which fails the restore in projects that treat warnings as errors. If no higher visible version
  exists, the restore fails with `NU1102`.
* An exact version reference (`Version="[1.2.3]"`) to a hidden version fails with `NU1102`.

Raise `MaxVersions` or set `IncludePreRelease` to `true` if a project needs a version that the filter hides.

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
