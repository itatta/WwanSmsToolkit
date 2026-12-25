namespace WwanDesk.Models;

public enum SmsFolder { Inbox, Sent, Drafts }
public enum SmsReadState { Unread, Read, Sent, Draft }

public sealed record SmsMessage
{
    public required string Id { get; init; }
    public required SmsFolder Folder { get; init; }
    public required string Address { get; init; }
    public required string Body { get; init; }
    public DateTimeOffset Timestamp { get; init; }
    public SmsReadState State { get; init; }
    public string? RawPdu { get; init; }
    public uint? DeviceIndex { get; init; }
    public List<uint> DeviceIndexes { get; init; } = new();
}
