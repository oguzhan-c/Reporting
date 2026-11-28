namespace CanFx.Reporting.Tests;

public class ReportExpressionTests
{
    private static readonly string[] Names = ["a", "n", "d", "s"];

    private static object? Eval(string text, object? a = null, object? n = null, object? d = null, object? s = null) =>
        ReportExpression.Parse(text, name => Array.IndexOf(Names, name.ToLowerInvariant())).Evaluate([a, n, d, s]);

    [Theory]
    [InlineData("1 + 2 * 3", 7)]
    [InlineData("(1 + 2) * 3", 9)]
    [InlineData("10 / 4", 2.5)]
    [InlineData("10 % 4", 2)]
    [InlineData("-[a] + 1", -4)]
    [InlineData("Round(2.345, 2)", 2.35)]
    [InlineData("Abs(-3) + Floor(2.7) + Ceiling(2.1)", 8)]
    [InlineData("Max(3, 7) - Min(3, 7)", 4)]
    [InlineData("Power(2, 10)", 1024)]
    public void Arithmetic(string text, double expected) => Assert.Equal((decimal)expected, Eval(text, a: 5));

    [Fact]
    public void Division_by_zero_and_null_arithmetic_give_null()
    {
        Assert.Null(Eval("10 / 0"));
        Assert.Null(Eval("[n] + 1"));
    }

    [Fact]
    public void Conditions_and_logic()
    {
        Assert.Equal("büyük", Eval("Iif([a] > 3, 'büyük', 'küçük')", a: 5));
        Assert.Equal("orta", Eval("Iif([a] > 10, 'büyük', [a] > 3, 'orta', 'küçük')", a: 5));
        Assert.Equal(1m, Eval("IsNull([n], 0) + 1"));
        Assert.Equal(true, Eval("IsNull([n])"));
        Assert.Equal(true, Eval("[a] > 3 and not ([a] = 4)", a: 5));
        Assert.Equal(true, Eval("[a] < 3 || [a] >= 5", a: 5));
        Assert.Equal(false, Eval("![a] = 5", a: 5)); // ! karşılaştırmanın tamamına uygulanır
        Assert.Equal(false, Eval("[n] = 1")); // boşla karşılaştırma yanlış
        Assert.Equal(7m, Eval("Coalesce([n], [a], 3)", a: 7));
    }

    [Fact]
    public void Text_functions()
    {
        Assert.Equal("a'bc", Eval("'a''b' + 'c'"));
        Assert.Equal("Mer", Eval("Substring([s], 0, 3)", s: "Merhaba"));
        Assert.Equal("MERHABA", Eval("Upper([s])", s: "Merhaba"));
        Assert.Equal(7m, Eval("Len([s])", s: "Merhaba"));
        Assert.Equal(true, Eval("Contains([s], 'HAB') and StartsWith([s], 'mer') and EndsWith([s], 'ba')", s: "Merhaba"));
        Assert.Equal("x-5", Eval("Concat('x', '-', [a])", a: 5));
    }

    [Fact]
    public void Date_functions()
    {
        var date = new DateTime(2024, 5, 17, 14, 30, 0); // cuma
        Assert.Equal(2024m, Eval("Year([d])", d: date));
        Assert.Equal(2m, Eval("Quarter([d])", d: date));
        Assert.Equal(5m, Eval("DayOfWeek([d])", d: date));
        Assert.Equal(14m, Eval("Hour([d])", d: date));
        Assert.Equal(20m, Eval("Week([d])", d: date));
        Assert.Equal(new DateTime(2024, 5, 17), Eval("Date([d])", d: date));
        Assert.Equal(new DateTime(2024, 7, 17, 14, 30, 0), Eval("AddMonths([d], 2)", d: date));
        Assert.Equal(14m, Eval("DateDiffDay([d], AddDays([d], 14))", d: date));
        Assert.Equal(true, Eval("[d] > '2024-01-01'", d: date)); // metin tarih olarak karşılaştırılır
    }

    private static readonly ReportDataType?[] Types = [ReportDataType.Number, ReportDataType.Number, ReportDataType.Date, ReportDataType.String];

    /// <summary>Tipli alanlar ve parametrelerle ayrıştırma.</summary>
    private static ReportExpression Typed(string text, Dictionary<string, ReportParameterBinding>? parameters = null, string culture = "tr-TR") =>
        ReportExpression.Parse(text, new ReportExpressionScope(name => Array.IndexOf(Names, name.ToLowerInvariant()))
        {
            FieldType = i => Types[i],
            Parameters = parameters,
            Culture = System.Globalization.CultureInfo.GetCultureInfo(culture),
        });

    private static Dictionary<string, ReportParameterBinding> Params(params (string Name, ReportDataType Type, bool Multi, object? Value)[] items) =>
        items.ToDictionary(i => i.Name, i => new ReportParameterBinding(i.Type, i.Multi, i.Value), StringComparer.OrdinalIgnoreCase);

    [Fact]
    public void In_and_between()
    {
        Assert.Equal(true, Eval("[s] in ('TR', 'DE')", s: "DE"));
        Assert.Equal(false, Eval("[s] not in ('TR', 'DE')", s: "DE"));
        Assert.Equal(false, Eval("[n] in (1, 2)")); // boş: yanlış
        Assert.Equal(false, Eval("[n] not in (1, 2)"));
        Assert.Equal(true, Eval("[a] between (1, 5)", a: 5));
        Assert.Equal(false, Eval("[a] between (6, 9)", a: 5));
        Assert.Equal(true, Eval("not [a] between (6, 9)", a: 5));
    }

    [Fact]
    public void Parameters_are_bound_and_multi_values_only_inside_in()
    {
        Dictionary<string, ReportParameterBinding> parameters = Params(("limit", ReportDataType.Number, false, 3m), ("codes", ReportDataType.String, true, new object?[] { "A", "B" }), ("none", ReportDataType.String, true, null));

        ReportExpression expression = Typed("[a] > ?limit and [s] in (?codes)", parameters);
        Assert.Equal(true, expression.Evaluate([5m, null, null, "B"]));
        Assert.Equal(false, expression.Evaluate([5m, null, null, "C"]));
        Assert.Equal(["codes", "limit"], expression.Parameters.Order(StringComparer.Ordinal));
        Assert.Equal(true, Typed("IsNull(?none) or [s] in (?none)", parameters).Evaluate([null, null, null, "X"]));

        ReportDefinitionException multi = Assert.Throws<ReportDefinitionException>(() => Typed("[s] = ?codes", parameters));
        Assert.Contains("çok değerli", multi.Message, StringComparison.Ordinal);
        Assert.Contains("'yok' parametresi yok", Assert.Throws<ReportDefinitionException>(() => Typed("?yok > 1", parameters)).Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("[a] * 'x'", "metinle '*' yapılamaz")]
    [InlineData("[d] + 1", "tarihle '+' yapılamaz")]
    [InlineData("[a] = 'x'", "sayı ile metin karşılaştırılamaz")]
    [InlineData("Year([a])", "'Year' fonksiyonunun 1. argümanı tarih olmalı (sayı verildi)")]
    [InlineData("Upper([a])", "metin olmalı")]
    [InlineData("[a] and true", "'and' işlecinin sol tarafı evet/hayır olmalı")]
    [InlineData("Iif([a], 1, 2)", "koşul")]
    public void Types_are_checked_while_parsing(string text, string message)
    {
        ReportDefinitionException ex = Assert.Throws<ReportDefinitionException>(() => Typed(text));
        Assert.Contains(message, ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Result_type_is_inferred()
    {
        Assert.Equal(ReportDataType.Number, Typed("[a] * 2").ResultType);
        Assert.Equal(ReportDataType.String, Typed("'x' + [s]").ResultType);
        Assert.Equal(ReportDataType.Date, Typed("AddMonths([d], 1)").ResultType);
        Assert.Equal(ReportDataType.Boolean, Typed("[s] in ('a')").ResultType);
        Assert.Equal(ReportDataType.String, Typed("Iif([a] > 1, 'büyük', 'küçük')").ResultType);
        Assert.Null(Typed("Iif([a] > 1, 'büyük', 0)").ResultType); // dallar farklı: bilinmiyor
        Assert.Equal(ReportDataType.Number, Typed("Coalesce([n], [a])").ResultType);
    }

    [Fact]
    public void Text_functions_use_the_culture()
    {
        Assert.Equal("İSTANBUL", Typed("Upper([s])").Evaluate([null, null, null, "istanbul"]));
        Assert.Equal("ısparta", Typed("Lower([s])").Evaluate([null, null, null, "ISPARTA"]));
        Assert.Equal(true, Typed("Contains([s], 'İST')").Evaluate([null, null, null, "istanbul"]));
        Assert.Equal("1.234,50", Typed("Format([a], 'N2')").Evaluate([1234.5m, null, null, null]));
        Assert.Equal("Merhaba dünya", Typed("Replace([s], 'Selam', 'Merhaba')").Evaluate([null, null, null, "Selam dünya"]));
        Assert.Equal("ba", Typed("Right([s], 2)").Evaluate([null, null, null, "Merhaba"]));
        Assert.Equal(new DateTime(2024, 5, 1), Typed("StartOfMonth([d])").Evaluate([null, null, new DateTime(2024, 5, 17, 9, 0, 0), null]));
    }

    [Fact]
    public void FormatString_and_inline_field_format_use_the_culture()
    {
        object?[] row = [1234.5m, 2m, new DateTime(2024, 5, 17), "Ada"];
        Assert.Equal("Ada: 1.234,50 (2)", Typed("FormatString('{0}: {1:N2} ({2})', [s], [a], [n])").Evaluate(row));
        Assert.Equal("17.05.2024", Typed("[d!dd.MM.yyyy]").Evaluate(row));
        Assert.Equal("Tarih: 17.05.2024", Typed("'Tarih: ' + [d!dd.MM.yyyy]").Evaluate(row));
        Assert.Equal(ReportDataType.String, Typed("[a!N0]").ResultType);
        Assert.Null(Typed("[d!dd.MM.yyyy]").Evaluate([null, null, null, null]));
        Assert.Throws<ReportDefinitionException>(() => Typed("FormatString('{1}', [s])").Evaluate(row));
        Assert.Throws<ReportDefinitionException>(() => Typed("[yok!N2]"));
    }

    [Fact]
    public void Limits_protect_the_server()
    {
        var limits = new ReportExpressionLimits { MaxLength = 50, MaxDepth = 5, MaxTextLength = 10 };
        ReportExpression Limited(string text) => ReportExpression.Parse(text, new ReportExpressionScope(name => Array.IndexOf(Names, name)) { Limits = limits });

        Assert.Contains("çok uzun", Assert.Throws<ReportDefinitionException>(() => Limited(new string('1', 60))).Message, StringComparison.Ordinal);
        Assert.Contains("çok derin", Assert.Throws<ReportDefinitionException>(() => Limited("((((((((1))))))))")).Message, StringComparison.Ordinal);
        Assert.Contains("metin sonucu çok uzun", Assert.Throws<ReportDefinitionException>(() => Limited("Concat([s], [s], [s])").Evaluate([null, null, null, "abcdef"])).Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Custom_functions_are_called()
    {
        var vat = new ReportFunction("KdvDahil", 1, 2, ReportDataType.Number, (args, _) => (decimal?)args[0] * (1 + ((decimal?)args.ElementAtOrDefault(1) ?? 0.2m)));
        ReportExpression expression = ReportExpression.Parse("KdvDahil([a]) + kdvdahil([a], 0.1)", new ReportExpressionScope(name => Array.IndexOf(Names, name))
        {
            Functions = new Dictionary<string, ReportFunction>(StringComparer.OrdinalIgnoreCase) { [vat.Name] = vat },
        });

        Assert.Equal(230m, expression.Evaluate([100m, null, null, null]));
        Assert.Equal(ReportDataType.Number, expression.ResultType);
    }

    [Theory]
    [InlineData("[x] + 1", "'x' alanı yok")]
    [InlineData("Foo(1)", "'Foo' fonksiyonu yok")]
    [InlineData("Round()", "argüman alır")]
    [InlineData("1 +", "ifade eksik")]
    [InlineData("'abc", "kapanmamış")]
    [InlineData("(1 + 2", "')' bekleniyordu")]
    [InlineData("1 2", "beklenmeyen")]
    public void Errors_are_explained(string text, string message)
    {
        ReportDefinitionException ex = Assert.Throws<ReportDefinitionException>(() => Eval(text));
        Assert.Contains(message, ex.Message, StringComparison.Ordinal);
    }
}
