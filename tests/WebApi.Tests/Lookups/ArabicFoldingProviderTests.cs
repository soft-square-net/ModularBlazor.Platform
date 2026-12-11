using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using soft.square.net.WebApi.Lookups;

namespace soft.square.net.WebApi.Tests.Lookups;

/// <summary>
/// The folded column of <c>FoldArabic()</c> translates to SQL on every supported provider (no database needed:
/// <c>ToQueryString</c> only translates). SQLite runs it for real in <see cref="LookupDefinitionTests"/>.
/// </summary>
public sealed class ArabicFoldingProviderTests
{
    public static TheoryData<string> Providers => ["sqlserver", "postgresql", "mysql", "oracle", "sqlite"];

    private static DbContextOptions<TestDb> Options(string provider)
    {
        var options = new DbContextOptionsBuilder<TestDb>();
        _ = provider switch
        {
            "sqlserver" => options.UseSqlServer("Server=none;Database=none"),
            "postgresql" => options.UseNpgsql("Host=none;Database=none"),
            "mysql" => options.UseMySQL("Server=none;Database=none"),
            "oracle" => options.UseOracle("Data Source=none"),
            _ => options.UseSqlite("Data Source=:memory:")
        };
        return options.Options;
    }

    [Theory]
    [MemberData(nameof(Providers))]
    public void The_folded_search_is_one_sql_query_with_a_replace_per_rule(string provider)
    {
        using var db = new TestDb(Options(provider));
        var a = Expression.Parameter(typeof(Article), "a");
        var title = Expression.Property(a, nameof(Article.Title));
        var lowered = Expression.Call(title, typeof(string).GetMethod(nameof(string.ToLower), Type.EmptyTypes)!);
        var term = new Box<string>(ArabicFolding.Fold("صوره"));
        var contains = Expression.Call(ArabicFolding.Column(lowered), typeof(string).GetMethod(nameof(string.Contains), [typeof(string)])!,
            Expression.Property(Expression.Constant(term), nameof(Box<string>.Value)));

        var sql = db.Articles.Where(Expression.Lambda<Func<Article, bool>>(contains, a)).ToQueryString();

        var replaces = sql.ToUpperInvariant().Split("REPLACE(", StringSplitOptions.None).Length - 1;
        replaces.ShouldBe(ArabicFolding.Replacements.Length + ArabicFolding.Removed.Length, sql);
        if (provider == "sqlserver") sql.ShouldContain("N'أ', N'ا'", customMessage: sql); // Unicode literals, not varchar '?'
    }
}
