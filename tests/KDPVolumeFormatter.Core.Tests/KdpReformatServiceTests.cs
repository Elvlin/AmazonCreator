using KDPVolumeFormatter.Core.Models;
using KDPVolumeFormatter.Core.Services;
using Xunit;

namespace KDPVolumeFormatter.Core.Tests;

public class KdpReformatServiceTests
{
    [Fact]
    public void DialogueLineWithAttribution_RemainsSeparateFromNarration()
    {
        var chapter = new Chapter
        {
            RawText = "\"Stop,\" he said.\nHe took a slow breath and glanced at the ruined gate.\nThen he stepped through."
        };

        KdpReformatService.ReformatChapter(
            chapter,
            SceneBreakStyle.AsterismsCentered,
            new KdpReformatOptions { MergeWebnovelParagraphs = true, ReplaceStatBlocks = false });

        var paras = chapter.CleanText.Split("\n\n");
        Assert.True(paras.Length >= 2);
        Assert.Equal("\"Stop,\" he said.", paras[0]);
        Assert.Contains("He took a slow breath", paras[1]);
    }

    [Fact]
    public void SceneBreakLineInsideDenseBlock_IsPreservedAndStyled()
    {
        var chapter = new Chapter
        {
            RawText = "The door shuddered.\n***\nSilence swallowed the hall."
        };

        KdpReformatService.ReformatChapter(
            chapter,
            SceneBreakStyle.AsterismsCentered,
            new KdpReformatOptions { MergeWebnovelParagraphs = true, ReplaceStatBlocks = false });

        Assert.Contains("* * *", chapter.CleanText);
        Assert.DoesNotContain("***", chapter.CleanText);
    }

    [Fact]
    public void QuotedSentenceEndCountsTowardSentenceSplit()
    {
        var chapter = new Chapter
        {
            RawText = "He whispered, \"No.\"\nShe nodded.\nThey waited.\nThe storm passed."
        };

        KdpReformatService.ReformatChapter(
            chapter,
            SceneBreakStyle.AsterismsCentered,
            new KdpReformatOptions { MergeWebnovelParagraphs = true, ReplaceStatBlocks = false });

        var paras = chapter.CleanText.Split("\n\n");
        Assert.True(paras.Length >= 1);
        Assert.Contains("He whispered, \"No.\"", paras[0]);
    }

    [Fact]
    public void UserStyleStatBlock_IsReplacedBySceneBreak()
    {
        var chapter = new Chapter
        {
            RawText = "In front of his eyes, a few interfaces started appearing.\n\n* * *\n\nName: Alex Campbell\nPower Level: 5\nProgenitor Transformation: 10/100%\nLifeforce: 324/200\n\n* * *\n\nSeeing the data, Alex knew the system simplified their strength."
        };

        KdpReformatService.ReformatChapter(
            chapter,
            SceneBreakStyle.AsterismsCentered,
            new KdpReformatOptions { MergeWebnovelParagraphs = true, ReplaceStatBlocks = true });

        Assert.DoesNotContain("Power Level:", chapter.CleanText);
        Assert.DoesNotContain("Lifeforce:", chapter.CleanText);
        Assert.Contains("* * *", chapter.CleanText);
    }

    [Fact]
    public void StatBlocks_ArePreservedByDefault()
    {
        var chapter = new Chapter
        {
            RawText = "Name: Alex Campbell\nPower Level: 5\nLifeforce: 324/200"
        };

        KdpReformatService.ReformatChapter(
            chapter,
            SceneBreakStyle.AsterismsCentered,
            new KdpReformatOptions { MergeWebnovelParagraphs = true });

        Assert.Contains("Name: Alex Campbell", chapter.CleanText);
        Assert.Contains("Power Level: 5", chapter.CleanText);
        Assert.Contains("Lifeforce: 324/200", chapter.CleanText);
    }

    [Fact]
    public void DuplicateSceneBreaks_AreCollapsed()
    {
        var chapter = new Chapter
        {
            RawText = "***\n\n***\n\n***\n\nText after."
        };

        KdpReformatService.ReformatChapter(
            chapter,
            SceneBreakStyle.AsterismsCentered,
            new KdpReformatOptions { MergeWebnovelParagraphs = true });

        var markerCount = chapter.CleanText.Split('\n').Count(l => l.Trim() == "* * *");
        Assert.Equal(1, markerCount);
    }

    [Fact]
    public void InlineNarrationThenDialogue_IsSplitIntoSeparateParagraphs()
    {
        var chapter = new Chapter
        {
            RawText = "\"Alright, I'm sorry.\n\nCan you stop glaring?\" Alex said as he looked at Emily over his shoulder. \"You should stop joking around, Alex. Anything can happen in a dungeon.\" Emily felt angry."
        };

        KdpReformatService.ReformatChapter(
            chapter,
            SceneBreakStyle.AsterismsCentered,
            new KdpReformatOptions { MergeWebnovelParagraphs = true });

        var paras = chapter.CleanText.Split("\n\n");
        Assert.True(paras.Length >= 3);
        Assert.Contains("Alex said as he looked at Emily over his shoulder.", paras[1]);
        Assert.StartsWith("\"You should stop joking around, Alex.", paras[2]);
    }

    [Fact]
    public void StatInfoBlock_RemainsMultiline_NotFlattenedIntoOneLine()
    {
        var chapter = new Chapter
        {
            RawText = "As he said this, many pieces of information were shown.\n\n______________________________\nName: Faerith Thalindra\nPower Level: 1.3\nLifeforce: 76/100\n[No bad intention detected; the target seemed surprised and felt shy.]\n_______________________________\n\n\"You what? Me?\""
        };

        KdpReformatService.ReformatChapter(
            chapter,
            SceneBreakStyle.AsterismsCentered,
            new KdpReformatOptions { MergeWebnovelParagraphs = true });

        Assert.Contains("Name: Faerith Thalindra\nPower Level: 1.3\nLifeforce: 76/100", chapter.CleanText);
        Assert.DoesNotContain("Name: Faerith Thalindra Power Level: 1.3 Lifeforce: 76/100", chapter.CleanText);
    }

    [Fact]
    public void LeadingDialogueThenNarration_SplitsAfterClosingQuote()
    {
        var chapter = new Chapter
        {
            RawText = "\"I don't get it.\n\nWhy doesn't this give any reaction, no matter what we do?\" The murky blood was something that one of the Awakeners found inside a dungeon."
        };

        KdpReformatService.ReformatChapter(
            chapter,
            SceneBreakStyle.AsterismsCentered,
            new KdpReformatOptions { MergeWebnovelParagraphs = true });

        var paras = chapter.CleanText.Split("\n\n");
        Assert.True(paras.Length >= 2);
        Assert.Contains(paras, p => p.StartsWith("\"I don't get it."));
        Assert.Contains(paras, p => p.StartsWith("Why doesn't this give any reaction, no matter what we do?"));
        Assert.Contains(paras, p => p.StartsWith("The murky blood was something"));
    }

    [Fact]
    public void DialogueAttributionThenNewQuote_SplitsIntoNewParagraph()
    {
        var chapter = new Chapter
        {
            RawText = "\"Wait, Mom, I wasn't a parasite. Didn't you know I was contributing to society? If I didn't buy those chapters or game items, did you know how many people couldn't eat? I single-handedly allowed hundreds to thousands of people to live. This allowed them to pay their bills and bring their kids to school. We didn't even need to say how the money they spent contributed back to society. So, I wasn't just enjoying life, Mom, I was helping people,\" Alex said with a proud tone. \"You what?\""
        };

        KdpReformatService.ReformatChapter(
            chapter,
            SceneBreakStyle.AsterismsCentered,
            new KdpReformatOptions { MergeWebnovelParagraphs = true });

        var paras = chapter.CleanText.Split("\n\n");
        Assert.True(paras.Length >= 2);
        Assert.Contains(paras, p => p.Contains("Alex said with a proud tone."));
        Assert.Contains(paras, p => p.Trim() == "\"You what?\"");
    }

    [Fact]
    public void TruncatedQuoteStartLine_IsKeptAsDialogueParagraph()
    {
        var chapter = new Chapter
        {
            RawText = "\"Wait, Mom,\" Alex said with a proud tone.\n\"You what?\nHe looked away."
        };

        KdpReformatService.ReformatChapter(
            chapter,
            SceneBreakStyle.AsterismsCentered,
            new KdpReformatOptions { MergeWebnovelParagraphs = true });

        var paras = chapter.CleanText.Split("\n\n");
        Assert.Contains(paras, p => p.StartsWith("\"You what?"));
        Assert.DoesNotContain(paras, p => p.Contains("\"You what? He looked away."));
    }

    [Fact]
    public void MultilineQuoteContinuation_StaysDialogueUntilClosingQuote()
    {
        var chapter = new Chapter
        {
            RawText = "\"Domestic violence!? Are you kidding me?\n\nYou only lazed around all day playing games!\n\nWhen I first met your father…\""
        };

        KdpReformatService.ReformatChapter(
            chapter,
            SceneBreakStyle.AsterismsCentered,
            new KdpReformatOptions { MergeWebnovelParagraphs = true });

        var paras = chapter.CleanText.Split("\n\n");
        Assert.Single(paras);
        Assert.StartsWith("\"Domestic violence!?", paras[0]);
        Assert.Contains("You only lazed around all day playing games!", paras[0]);
        Assert.EndsWith("father…\"", paras[0]);
    }
    [Fact]
    public void InlineSoundEffectBurst_IsSplitIntoStandaloneParagraph()
    {
        var chapter = new Chapter
        {
            RawText = "With a powerful swing, he smacked the dragon's head. BAM!!! Bam!!! Many stars emerged from the hit."
        };

        KdpReformatService.ReformatChapter(
            chapter,
            SceneBreakStyle.AsterismsCentered,
            new KdpReformatOptions { MergeWebnovelParagraphs = true, ReplaceStatBlocks = false });

        var paras = chapter.CleanText.Split("\n\n");
        Assert.True(paras.Length >= 3);
        Assert.Equal("With a powerful swing, he smacked the dragon's head.", paras[0]);
        Assert.Equal("BAM!!! Bam!!!", paras[1]);
        Assert.Equal("Many stars emerged from the hit.", paras[2]);
    }

    [Fact]
    public void StandaloneSoundEffectBurst_RemainsIsolated()
    {
        var chapter = new Chapter
        {
            RawText = "He charged.\nBAM!!!\nThe dragon staggered."
        };

        KdpReformatService.ReformatChapter(
            chapter,
            SceneBreakStyle.AsterismsCentered,
            new KdpReformatOptions { MergeWebnovelParagraphs = true, ReplaceStatBlocks = false });

        var paras = chapter.CleanText.Split("\n\n");
        Assert.Contains("BAM!!!", paras);
        Assert.DoesNotContain(paras, p => p.Contains("He charged. BAM!!!"));
        Assert.DoesNotContain(paras, p => p.Contains("BAM!!! The dragon staggered."));
    }

    [Fact]
    public void OneLineDialogueAttributionThenNarration_IsSplit()
    {
        var chapter = new Chapter
        {
            RawText = "\"This kind of brainless person would be killed without mercy in my family. He acts like a virgin who's never seen anyone attractive,\" Mingyue mumbled. The competition among the younger generation was also intense. \"To think they can mass-produce artifacts like this.\""
        };

        KdpReformatService.ReformatChapter(
            chapter,
            SceneBreakStyle.AsterismsCentered,
            new KdpReformatOptions { MergeWebnovelParagraphs = true, ReplaceStatBlocks = false });

        var paras = chapter.CleanText.Split("\n\n");
        Assert.True(paras.Length >= 3, string.Join(" || ", paras));
        Assert.Contains("Mingyue mumbled.", paras[0]);
        Assert.StartsWith("The competition among the younger generation", paras[1]);
        Assert.StartsWith("\"To think they can mass-produce artifacts like this.\"", paras[2]);
    }
}

