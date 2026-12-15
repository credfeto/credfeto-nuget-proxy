namespace Credfeto.Nuget.Proxy.Stats.Interfaces;

public interface IStatsRecorder
{
    void RecordServed(string packageId, string version);

    void RecordFiltered(string packageId, int versionsRemoved);
}
