using System.Text.RegularExpressions;
using Inventory.Api.Infrastructure;
using Inventory.Domain;
using Inventory.Domain.Stock;
using Microsoft.AspNetCore.Http;

namespace Inventory.Architecture.Tests;

public partial class DependencyRules
{
    [Fact]
    public void Domain_references_only_the_base_class_library()
    {
        var references = typeof(DomainException).Assembly.GetReferencedAssemblies().Select(a => a.Name!);
        var allowed = new Func<string, bool>(n => n == "netstandard" || n == "mscorlib" || n.StartsWith("System", StringComparison.Ordinal));
        Assert.All(references, name => Assert.True(allowed(name), $"Domain must not reference {name}."));
    }

    [Fact]
    public void A_slice_never_uses_another_slice()
    {
        var features = Path.Combine(RepoRoot(), "src", "Inventory.Api", "Features");
        var slices = Directory.GetDirectories(features).SelectMany(Directory.GetDirectories).ToList();
        Assert.NotEmpty(slices);

        foreach (var slice in slices)
        {
            var own = $"Inventory.Api.Features.{Path.GetFileName(Path.GetDirectoryName(slice))}.{Path.GetFileName(slice)}";
            foreach (var file in Directory.GetFiles(slice, "*.cs"))
            {
                foreach (Match m in FeatureNamespace().Matches(File.ReadAllText(file)))
                {
                    Assert.True(m.Value == own, $"{Path.GetFileName(file)} uses {m.Value}, which belongs to another slice.");
                }
            }
        }
    }

    [Fact]
    public void File_names_start_with_the_slice_name()
    {
        var features = Path.Combine(RepoRoot(), "src", "Inventory.Api", "Features");
        foreach (var slice in Directory.GetDirectories(features).SelectMany(Directory.GetDirectories))
        {
            Assert.All(Directory.GetFiles(slice, "*.cs"), f =>
                Assert.StartsWith(Path.GetFileName(slice) + ".", Path.GetFileName(f), StringComparison.Ordinal));
        }
    }

    [Fact]
    public void Every_domain_error_has_an_explicit_status_in_the_one_mapping()
    {
        var errors = typeof(DomainException).Assembly.GetTypes()
            .Where(t => typeof(DomainException).IsAssignableFrom(t) && !t.IsAbstract)
            .Append(typeof(ConcurrencyConflictException))
            .ToList();
        Assert.Contains(typeof(InsufficientStockException), errors);
        Assert.All(errors, t => Assert.True(ProblemMapping.ByType.ContainsKey(t), $"{t.Name} has no status in ProblemMapping."));
    }

    [Fact]
    public void Only_plain_domain_exceptions_answer_400_and_every_named_rule_answers_409()
    {
        // A subtype exists to name a state rule ("could succeed later"), so it is 409; input errors stay plain DomainException.
        Assert.All(ProblemMapping.ByType, pair => Assert.Equal(
            pair.Key == typeof(DomainException) ? StatusCodes.Status400BadRequest : StatusCodes.Status409Conflict, pair.Value.Status));
    }

    [Fact]
    public void An_unlisted_exception_is_not_answered_as_a_rule()
    {
        Assert.Null(ProblemMapping.For(new InvalidOperationException()));
        Assert.Equal(StatusCodes.Status400BadRequest, ProblemMapping.For(new DomainException("x"))?.Status);
    }

    [Fact]
    public void No_slice_builds_its_own_400_or_409()
    {
        var features = Path.Combine(RepoRoot(), "src", "Inventory.Api", "Features");
        var files = Directory.GetFiles(features, "*.cs", SearchOption.AllDirectories);
        Assert.NotEmpty(files);
        Assert.All(files, file =>
        {
            var match = OwnErrorAnswer().Match(File.ReadAllText(file));
            Assert.False(match.Success, $"{Path.GetFileName(file)} uses '{match.Value}'. Throw a domain exception and let ProblemMapping answer.");
        });
    }

    [GeneratedRegex(@"\bcatch\b|\b(TypedResults|Results)\.(BadRequest|Conflict|ValidationProblem|Problem|StatusCode|UnprocessableEntity)\b")]
    private static partial Regex OwnErrorAnswer();

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Inventory.slnx")))
        {
            dir = dir.Parent;
        }

        return dir?.FullName ?? throw new InvalidOperationException("Inventory.slnx not found above " + AppContext.BaseDirectory);
    }

    [GeneratedRegex(@"Inventory\.Api\.Features\.[A-Za-z]+\.[A-Za-z]+")]
    private static partial Regex FeatureNamespace();
}
