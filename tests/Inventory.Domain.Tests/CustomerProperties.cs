using CsCheck;
using Inventory.Domain.Selling;

namespace Inventory.Domain.Tests;

public class CustomerProperties
{
    [Fact]
    public void Names_of_1_to_100_characters_are_accepted_and_trimmed() =>
        Gen.Select(Gen.String[Gen.Char["ab Z9-"], 1, Customer.MaxLength], Gen.Int[0, 3], Gen.Int[0, 3]).Sample((name, left, right) =>
        {
            var trimmed = name.Trim();
            var input = new string(' ', left) + name + new string(' ', right);
            if (trimmed.Length == 0)
            {
                Assert.Throws<DomainException>(() => Customer.Parse(input));
            }
            else
            {
                Assert.Equal(trimmed, Customer.Parse(input).Name);
                Assert.Equal(trimmed, Customer.Parse(input).ToString());
            }
        });

    [Fact]
    public void Empty_blank_null_or_too_long_names_are_rejected() =>
        Gen.OneOf(Gen.Const((string?)null), Gen.Const((string?)""), Gen.Const((string?)"   "),
                  Gen.String[Gen.Char["abc"], Customer.MaxLength + 1, Customer.MaxLength + 20].Select(s => (string?)s)).Sample(input =>
        {
            var ex = Assert.Throws<DomainException>(() => Customer.Parse(input));
            Assert.Equal($"Customer must have 1 to 100 characters (was {input?.Trim().Length ?? 0}).", ex.Message);
        });

    [Fact]
    public void The_length_limit_is_exactly_100_characters()
    {
        Assert.Equal(Customer.MaxLength, Customer.Parse(new string('a', 100)).Name.Length);
        Assert.Throws<DomainException>(() => Customer.Parse(new string('a', 101)));
    }
}
