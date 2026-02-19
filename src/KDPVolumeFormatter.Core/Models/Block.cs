namespace KDPVolumeFormatter.Core.Models;

public sealed class Block
{
    public string BlockId { get; set; } = "";
    public BlockType Type { get; set; }
    public string Text { get; set; } = "";
}
