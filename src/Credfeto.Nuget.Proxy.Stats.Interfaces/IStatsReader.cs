using System;
using Credfeto.Nuget.Proxy.Models.Models;

namespace Credfeto.Nuget.Proxy.Stats.Interfaces;

public interface IStatsReader
{
    StatsResponse GetStats(bool vulnerableOnly, DateTimeOffset? since);
}
