using Xunit;

namespace SumaFile.IntelligentAutoTagger.Tests;

public sealed class SiglipTokenizerTests
{
    private static readonly string? Folder = Environment.GetEnvironmentVariable("SF_TAGGER_MODEL");
    private static readonly Lazy<SiglipTokenizer> Tokenizer = new(() =>
        new SiglipTokenizer(File.ReadAllBytes(Path.Combine(Folder!, "tokenizer.json"))));

    public sealed class TokenizerFactAttribute : FactAttribute
    {
        public TokenizerFactAttribute()
        {
            if (string.IsNullOrWhiteSpace(Folder) || !File.Exists(Path.Combine(Folder, "tokenizer.json")))
                Skip = "Set SF_TAGGER_MODEL to a SigLIP 2 model folder containing tokenizer.json.";
        }
    }

    [Fact]
    public void RejectsMissingTokenizerData() =>
        Assert.Throws<InvalidDataException>(() => new SiglipTokenizer("{}"u8.ToArray()));

    // Reference vectors from Transformers 5.27.1 Siglip2Tokenizer using the pinned pack.
    [TokenizerFact]
    public void LowercasesPhotoPromptsAndAddsOnlyEos()
    {
        var tokenizer = Tokenizer.Value;
        Assert.Equal(new long[] { 1 }, tokenizer.Encode(""));
        Assert.Equal(new long[] { 883, 603, 476, 2686, 576, 4401, 235265, 1 },
            tokenizer.Encode("This is a photo of Cat."));
        Assert.Equal(new long[] { 883, 603, 476, 2686, 576, 34334, 235265, 1 },
            tokenizer.Encode("THIS IS A PHOTO OF BICYCLE."));
    }

    [TokenizerFact]
    public void KeepsWhitespacePunctuationAndDigits()
    {
        var tokenizer = Tokenizer.Value;
        Assert.Equal(new long[] { 139, 235250, 226, 5817, 576, 139, 235250, 108, 12240, 235341, 1 },
            tokenizer.Encode("  A\tPhoto of  a\nDOG!"));
        Assert.Equal(new long[] { 2189, 235303, 235251, 692, 1443, 235248, 235284, 235276, 235284, 235318, 182554, 1 },
            tokenizer.Encode("Can't you see 2026?!!"));
    }

    [TokenizerFact]
    public void PreservesUnicodeAndFallsBackToUtf8ForUnseenRunes()
    {
        var tokenizer = Tokenizer.Value;
        Assert.Equal(new long[] { 81453, 182011, 64686, 30485, 235607, 79937, 1 },
            tokenizer.Encode("Café coöperate 你好 😀"));
        Assert.Equal(new long[] { 51344, 236703, 1 }, tokenizer.Encode("cafe\u0301"));
        Assert.Equal(new long[] { 1661, 241780, 27478, 1 }, tokenizer.Encode("KİTTER"));
        Assert.Equal(new long[] { 457, 364, 345, 345, 243532, 457, 377, 345, 346, 1 },
            tokenizer.Encode("\U00013000🐈\U00020001"));
    }

    [TokenizerFact]
    public void ReservesOnePositionForEosAndRejectsOverflow()
    {
        var tokenizer = Tokenizer.Value;
        Assert.Equal(64, tokenizer.Encode(new string('1', 63)).Length);
        Assert.Throws<InvalidDataException>(() => tokenizer.Encode(new string('1', 64)));
        Assert.Throws<InvalidDataException>(() => tokenizer.Encode(new string('x', 10_000)));
    }
}
