using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Credfeto.Nuget.Proxy.Models.Config;
using Credfeto.Nuget.Proxy.Server.Helpers.Exceptions;
using Microsoft.Extensions.Configuration;

namespace Credfeto.Nuget.Proxy.Server.Helpers;

// Read by hand rather than with the reflection-based configuration binder, so it stays trim and AOT safe.
// A setting that is absent keeps the value the options already hold.
public static class ProxyServerConfigBinder
{
    public static void Bind(IConfigurationSection section, ProxyServerConfig options)
    {
        options.UpstreamUrls = ReadList(
            items: section.GetSection(nameof(ProxyServerConfig.UpstreamUrls)),
            current: options.UpstreamUrls
        );
        options.PublicUrl = ReadUri(
            parent: section,
            key: nameof(ProxyServerConfig.PublicUrl),
            current: options.PublicUrl
        );
        options.Metadata = section[nameof(ProxyServerConfig.Metadata)] ?? options.Metadata;
        options.Packages = section[nameof(ProxyServerConfig.Packages)] ?? options.Packages;
        options.JsonMaxAgeSeconds = ReadInt32(
            parent: section,
            key: nameof(ProxyServerConfig.JsonMaxAgeSeconds),
            current: options.JsonMaxAgeSeconds
        );

        BindFiltering(section: section.GetSection(nameof(ProxyServerConfig.Filtering)), options: options.Filtering);
        BindStats(section: section.GetSection(nameof(ProxyServerConfig.Stats)), options: options.Stats);
    }

    private static void BindFiltering(IConfigurationSection section, FilteringConfig options)
    {
        options.IncludePreRelease = ReadBoolean(
            parent: section,
            key: nameof(FilteringConfig.IncludePreRelease),
            current: options.IncludePreRelease
        );
        options.MaxVersions = ReadInt32(
            parent: section,
            key: nameof(FilteringConfig.MaxVersions),
            current: options.MaxVersions
        );
        options.MinAge = ReadTimeSpan(parent: section, key: nameof(FilteringConfig.MinAge), current: options.MinAge);
        options.MinAgeExempt = ReadList(
            items: section.GetSection(nameof(FilteringConfig.MinAgeExempt)),
            current: options.MinAgeExempt
        );
        options.HideVulnerable = ReadBoolean(
            parent: section,
            key: nameof(FilteringConfig.HideVulnerable),
            current: options.HideVulnerable
        );
        options.MinVulnerabilitySeverity = ReadSeverity(
            parent: section,
            key: nameof(FilteringConfig.MinVulnerabilitySeverity),
            current: options.MinVulnerabilitySeverity
        );
    }

    private static void BindStats(IConfigurationSection section, StatsConfig options)
    {
        options.Enabled = ReadBoolean(parent: section, key: nameof(StatsConfig.Enabled), current: options.Enabled);
        options.Path = section[nameof(StatsConfig.Path)] ?? options.Path;
    }

    private static List<string> ReadList(IConfigurationSection items, List<string> current)
    {
        List<string> values = [.. items.GetChildren().Select(child => child.Value).OfType<string>()];

        return values.Count == 0 ? current : values;
    }

    private static bool ReadBoolean(IConfigurationSection parent, string key, bool current)
    {
        IConfigurationSection setting = parent.GetSection(key);

        return setting.Value switch
        {
            null => current,
            string value when bool.TryParse(value: value, out bool parsed) => parsed,
            _ => throw InvalidValue(setting),
        };
    }

    private static int ReadInt32(IConfigurationSection parent, string key, int current)
    {
        IConfigurationSection setting = parent.GetSection(key);

        return setting.Value switch
        {
            null => current,
            string value
                when int.TryParse(
                    s: value,
                    style: NumberStyles.Integer,
                    provider: CultureInfo.InvariantCulture,
                    out int parsed
                ) => parsed,
            _ => throw InvalidValue(setting),
        };
    }

    private static TimeSpan ReadTimeSpan(IConfigurationSection parent, string key, TimeSpan current)
    {
        IConfigurationSection setting = parent.GetSection(key);

        return setting.Value switch
        {
            null => current,
            string value
                when TimeSpan.TryParse(
                    input: value,
                    formatProvider: CultureInfo.InvariantCulture,
                    out TimeSpan parsed
                ) => parsed,
            _ => throw InvalidValue(setting),
        };
    }

    private static Uri ReadUri(IConfigurationSection parent, string key, Uri current)
    {
        IConfigurationSection setting = parent.GetSection(key);

        // A relative URI is accepted here so the PublicUrl validation reports it with its own message
        return setting.Value switch
        {
            null => current,
            string value when Uri.TryCreate(uriString: value, uriKind: UriKind.RelativeOrAbsolute, out Uri? parsed) =>
                parsed,
            _ => throw InvalidValue(setting),
        };
    }

    private static VulnerabilitySeverity ReadSeverity(
        IConfigurationSection parent,
        string key,
        VulnerabilitySeverity current
    )
    {
        IConfigurationSection setting = parent.GetSection(key);

        // An undefined numeric value is accepted here so the MinVulnerabilitySeverity validation reports it
        return setting.Value switch
        {
            null => current,
            string value when Enum.TryParse(value: value, ignoreCase: true, out VulnerabilitySeverity parsed) => parsed,
            _ => throw InvalidValue(setting),
        };
    }

    private static InvalidProxyConfigException InvalidValue(IConfigurationSection setting)
    {
        return new($"Invalid value for {setting.Path}: \"{setting.Value}\"");
    }
}
