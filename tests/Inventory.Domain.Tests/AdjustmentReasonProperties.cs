using CsCheck;
using Inventory.Domain.Adjusting;

namespace Inventory.Domain.Tests;

public class AdjustmentReasonProperties
{
    private static readonly string[] Texts = ["damaged", "expired", "lost", "found"];

    [Fact]
    public void Every_reason_round_trips_through_its_text_in_any_case_and_padding() =>
        Gen.Select(Gen.Enum<AdjustmentReason>(), Gen.Bool, Gen.String[Gen.Char[" \t"], 0, 3]).Sample((reason, upper, pad) =>
        {
            var text = AdjustmentReasons.Text(reason);
            Assert.Equal(reason, AdjustmentReasons.Parse(pad + (upper ? text.ToUpperInvariant() : text) + pad));
        });

    [Fact]
    public void Only_found_adds_units() =>
        Gen.Enum<AdjustmentReason>().Sample(reason =>
            Assert.Equal(reason == AdjustmentReason.Found, AdjustmentReasons.Adds(reason)));

    [Theory]
    [InlineData(AdjustmentReason.Damaged, "damaged")]
    [InlineData(AdjustmentReason.Expired, "expired")]
    [InlineData(AdjustmentReason.Lost, "lost")]
    [InlineData(AdjustmentReason.Found, "found")]
    public void The_text_of_each_reason_is_fixed(AdjustmentReason reason, string text) =>
        Assert.Equal(text, AdjustmentReasons.Text(reason));

    [Fact]
    public void Any_other_text_is_rejected_and_named() =>
        Gen.String.Where(s => !Texts.Contains(s.Trim().ToLowerInvariant())).Sample(s =>
        {
            var error = Assert.Throws<DomainException>(() => AdjustmentReasons.Parse(s));
            Assert.Equal($"Reason must be damaged, expired, lost or found (was '{s}').", error.Message);
        });

    [Fact]
    public void A_missing_reason_is_rejected() =>
        Assert.Equal("Reason must be damaged, expired, lost or found (was '').",
            Assert.Throws<DomainException>(() => AdjustmentReasons.Parse(null)).Message);

    [Fact]
    public void An_undefined_reason_has_no_text_and_no_direction() =>
        Gen.Int.Where(i => !Enum.IsDefined((AdjustmentReason)i)).Sample(i =>
        {
            Assert.Equal($"Adjustment reason {i} is unknown.", Assert.Throws<DomainException>(() => AdjustmentReasons.Text((AdjustmentReason)i)).Message);
            Assert.Equal($"Adjustment reason {i} is unknown.", Assert.Throws<DomainException>(() => AdjustmentReasons.Adds((AdjustmentReason)i)).Message);
        });
}
