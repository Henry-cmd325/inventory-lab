using CsCheck;
using Inventory.Domain.Adjusting;

namespace Inventory.Domain.Tests;

public class AdjustmentNoteProperties
{
    private static readonly Gen<string> Padding = Gen.String[Gen.Char[" \t\n"], 0, 3];

    [Fact]
    public void A_note_up_to_the_maximum_is_kept_trimmed() =>
        Gen.Select(Gen.String[Gen.Char.AlphaNumeric, 1, AdjustmentNote.MaxLength], Padding).Sample((text, pad) =>
            Assert.Equal(text, AdjustmentNote.From(pad + text + pad).Value));

    [Fact]
    public void A_longer_note_is_rejected_with_its_length() =>
        Gen.Select(Gen.String[Gen.Char.AlphaNumeric, AdjustmentNote.MaxLength + 1, AdjustmentNote.MaxLength + 50], Padding).Sample((text, pad) =>
        {
            var error = Assert.Throws<DomainException>(() => AdjustmentNote.From(pad + text + pad));
            Assert.Equal($"Note must have at most {AdjustmentNote.MaxLength} characters (was {text.Length}).", error.Message);
        });

    [Fact]
    public void Blank_or_missing_input_means_no_note() =>
        Padding.Sample(blank =>
        {
            Assert.Null(AdjustmentNote.From(blank).Value);
            Assert.Equal(default, AdjustmentNote.From(blank));
        });

    [Fact]
    public void Null_means_no_note() => Assert.Null(AdjustmentNote.From(null).Value);

    [Theory]
    [InlineData(AdjustmentNote.MaxLength, true)]
    [InlineData(AdjustmentNote.MaxLength + 1, false)]
    [InlineData(1, true)]
    public void The_edges_of_the_length(int length, bool accepted)
    {
        var text = new string('x', length);
        if (accepted) Assert.Equal(text, AdjustmentNote.From(text).Value);
        else Assert.Throws<DomainException>(() => AdjustmentNote.From(text));
    }
}
