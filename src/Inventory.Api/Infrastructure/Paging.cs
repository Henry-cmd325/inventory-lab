using Inventory.Domain;

namespace Inventory.Api.Infrastructure;

/// <summary>Which page of a list the client asked for. Page numbers start at 1; a page has 1 to <see cref="MaxSize"/> items.</summary>
public readonly record struct PageRequest(int Page, int Size)
{
    public const int DefaultSize = 20;
    public const int MaxSize = 100;

    /// <summary>Rows to skip before this page.</summary>
    public long Offset => (long)(Page - 1) * Size;

    /// <summary>Reads paging from query parameters. Missing values take the defaults; bad values answer 400.</summary>
    public static PageRequest From(int? page, int? size)
    {
        var p = page ?? 1;
        var s = size ?? DefaultSize;
        if (p < 1)
        {
            throw new DomainException($"Page must be 1 or more (was {p}).");
        }

        if (s is < 1 or > MaxSize)
        {
            throw new DomainException($"Page size must be between 1 and {MaxSize} (was {s}).");
        }

        return new PageRequest(p, s);
    }
}

/// <summary>One page of a list, with the total so clients can show "page 2 of 7".</summary>
public sealed record Page<T>(IReadOnlyList<T> Items, int PageNumber, int PageSize, long TotalCount);
