namespace KDPVolumeFormatter.Core.Services;

/// <summary>Options for Reformat for KDP. Passed from app (e.g. Detection rules from Settings).</summary>
public sealed class KdpReformatOptions
{
    /// <summary>Regex patterns from Settings → Detection rules. Lines matching any pattern are removed.</summary>
    public IReadOnlyList<string>? DetectionRules { get; set; }

    /// <summary>If true, replace stat/UI blocks (label: value, [ ... ], _____) with one scene break. Default false to avoid content loss.</summary>
    public bool ReplaceStatBlocks { get; set; } = false;

    /// <summary>If true, run KDP paragraph normalization (dialogue/bracket/emphasis/scene break kept separate; narration merged). Default true.</summary>
    public bool MergeWebnovelParagraphs { get; set; } = true;
}
