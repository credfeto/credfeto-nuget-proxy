namespace Credfeto.Nuget.Proxy.Stats.Interfaces;

public interface IStatsRecorder
{
    bool Enabled { get; }

    void RecordServed(string packageId, string version);

    void RecordFiltered(string packageId, int versionsRemoved);
}
