// FilterFallbackTests.cs: sağlayıcı süzgeçli sorguyu çalıştıramazsa satırlar süzgeçsiz okunur ve bellekte süzülür.
using System.Collections;
using System.Linq.Expressions;
using Microsoft.Extensions.DependencyInjection;

namespace CanFx.Reporting.Tests;

public sealed record FragileRow(string Name, decimal Amount);

public sealed class FilterFallbackTests
{
    private static readonly FragileRow[] Rows = [new("a", 5m), new("b", 20m), new("c", 30m)];

    [Fact]
    public async Task Rows_are_filtered_in_memory_when_the_provider_cannot_run_the_filter()
    {
        var source = new FragileQuery<FragileRow>(Rows.AsQueryable(), broken: false);
        var services = new ServiceCollection();
        services.AddCanReporting().AddSource("fragile", _ => source);
        await using ServiceProvider provider = services.BuildServiceProvider();
        await using AsyncServiceScope scope = provider.CreateAsyncScope();
        var definition = new ReportDefinition { DataSource = "fragile", FilterExpression = "[amount] > 10" };

        ReportRows rows = await scope.ServiceProvider.GetRequiredService<IReportService>().ReadRowsAsync(definition, null, TestContext.Current.CancellationToken);

        Assert.Equal(["b", "c"], rows.Data.Rows.Select(r => (string?)r[rows.Data.IndexOf("name")]).Order());
        Assert.True(source.State.FilteredAttempts > 0);
    }

    /// <summary>Süzgeç (Where) eklenmiş sorguyu okurken hata veren sorgu: çeviriyi kabul edip çalıştırırken reddeden sağlayıcıyı taklit eder.</summary>
    private sealed class FragileState
    {
        public int FilteredAttempts { get; set; }
    }

    private sealed class FragileQuery<T>(IQueryable<T> inner, bool broken, FragileState? state = null) : IQueryable<T>, IQueryProvider
    {
        public FragileState State { get; } = state ?? new FragileState();

        public Type ElementType => inner.ElementType;

        public Expression Expression => inner.Expression;

        public IQueryProvider Provider => this;

        public IEnumerator<T> GetEnumerator()
        {
            if (broken)
            {
                State.FilteredAttempts++;
                throw new InvalidCastException("Sağlayıcı bu süzgeci çalıştıramıyor.");
            }

            return inner.GetEnumerator();
        }

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

        public IQueryable<TElement> CreateQuery<TElement>(Expression expression) =>
            new FragileQuery<TElement>(inner.Provider.CreateQuery<TElement>(expression), broken || expression.ToString().Contains(".Where(", StringComparison.Ordinal), State);

        public IQueryable CreateQuery(Expression expression) => inner.Provider.CreateQuery(expression);

        public TResult Execute<TResult>(Expression expression) => inner.Provider.Execute<TResult>(expression);

        public object? Execute(Expression expression) => inner.Provider.Execute(expression);
    }
}
