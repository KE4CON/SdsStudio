namespace SdsStudio.Tests;

/// <summary>
/// Every test class that binds a real socket, runs a background reader/relay loop, or asserts on something a
/// timer or background task produces is tagged <c>[Collection(SerialIoCollection.Name)]</c>. The collection
/// runs on its own — never alongside the parallel unit-test pool — so the timing-sensitive work is not starved
/// of CPU under full-suite load (KE4CON Engineering Standard, QA.md "Keeping tests trustworthy"; learned on
/// IcomRigControl, 2026-12-05). Inject a fake reply only after the request has been seen, never after a bare delay.
/// </summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class SerialIoCollection
{
    public const string Name = "SerialIo";
}
