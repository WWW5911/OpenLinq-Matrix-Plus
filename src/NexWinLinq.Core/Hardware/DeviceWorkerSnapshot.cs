namespace NexWinLinq.Core.Hardware;

/// <summary>
/// Immutable public state for the device worker. Counters describe transmission
/// activity only; they never expose framebuffer contents. Port of
/// DeviceWorkerSnapshot from src/nextuxlinq/device_worker.py.
/// </summary>
public sealed record DeviceWorkerSnapshot
{
    public bool Running { get; init; }
    public bool DeviceAvailable { get; init; }
    public string? DevicePath { get; init; }
    public string? MultipleDeviceWarning { get; init; }
    public string? LastDisplayError { get; init; }
    public int PendingCommands { get; init; }
    public long SuccessfulUploads { get; init; }
    public long FrameSubmissionsReceived { get; init; }
    public long DuplicateFramesSkipped { get; init; }
    public long FrameTransactionsFailed { get; init; }
    public DateTime? LastFrameTransmissionUtc { get; init; }
}
