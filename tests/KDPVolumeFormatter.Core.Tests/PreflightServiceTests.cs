using KDPVolumeFormatter.Core.Models;
using KDPVolumeFormatter.Core.Services;
using Xunit;

namespace KDPVolumeFormatter.Core.Tests;

public class PreflightServiceTests
{
    [Fact]
    public void Run_FlagsDisabledTocAndSuspiciousMergedDialogue()
    {
        var chapter = new Chapter
        {
            ChapterId = "ch1",
            CleanText = "\"Run,\" he said. The corridor shook violently and the dust kept falling from the ceiling as alarms screamed, and everyone froze because nobody knew where the collapse would hit next."
        };

        var project = new Project
        {
            Metadata = new BookMetadata { Title = "T", Author = "A" },
            Chapters = new List<Chapter> { chapter },
            FormatProfiles = new FormatProfileSet { Kindle = new KindleProfile { TocEnabled = false } }
        };

        var issues = PreflightService.Run(project);

        Assert.Contains(issues, i => i.Message.Contains("Kindle TOC is disabled"));
        Assert.Contains(issues, i => i.Message.Contains("Possible dialogue+narration merge"));
    }

    [Fact]
    public void Run_FlagsLeftoverStatBlockPatterns()
    {
        var chapter = new Chapter
        {
            ChapterId = "ch2",
            CleanText = "HP: 120\nMP: 50\n\nHe kept walking."
        };

        var project = new Project
        {
            Metadata = new BookMetadata { Title = "T", Author = "A" },
            Chapters = new List<Chapter> { chapter }
        };

        var issues = PreflightService.Run(project);

        Assert.Contains(issues, i => i.Message.Contains("leftover stat/UI block") && i.Location?.ChapterId == "ch2");
    }

    [Fact]
    public void Run_DoesNotFlagSingleColonProseLineAsStatBlock()
    {
        var chapter = new Chapter
        {
            ChapterId = "ch3",
            CleanText = "He had one thought: survive.\n\nThen he kept running."
        };

        var project = new Project
        {
            Metadata = new BookMetadata { Title = "T", Author = "A" },
            Chapters = new List<Chapter> { chapter }
        };

        var issues = PreflightService.Run(project);

        Assert.DoesNotContain(issues, i => i.Message.Contains("leftover stat/UI block") && i.Location?.ChapterId == "ch3");
    }

    [Fact]
    public void Run_DoesNotFlagDialogueAttributionTailAsMergedDialogue()
    {
        var chapter = new Chapter
        {
            ChapterId = "ch4",
            CleanText = "\"Enough nonsense,\" he said, looking at her with a tired expression and a long sigh."
        };

        var project = new Project
        {
            Metadata = new BookMetadata { Title = "T", Author = "A" },
            Chapters = new List<Chapter> { chapter }
        };

        var issues = PreflightService.Run(project);

        Assert.DoesNotContain(issues, i => i.Message.Contains("Possible dialogue+narration merge") && i.Location?.ChapterId == "ch4");
    }
}
