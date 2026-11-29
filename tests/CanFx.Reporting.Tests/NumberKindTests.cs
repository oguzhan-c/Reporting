// NumberKindTests.cs: tam sayı parametresi küsurat kabul etmez; ondalık ve kayan kabul eder.
namespace CanFx.Reporting.Tests;

public sealed class NumberKindTests
{
    [Fact]
    public void Integer_parameter_rejects_fractions()
    {
        var whole = new ReportParameter("adet", ReportDataType.Number) { NumberKind = ReportNumberKind.Integer };
        var any = new ReportParameter("oran", ReportDataType.Number) { NumberKind = ReportNumberKind.Float };

        Assert.Equal(3m, ReportParameterResolver.Convert(whole, "3"));
        Assert.Throws<ReportDefinitionException>(() => ReportParameterResolver.Convert(whole, "3.5"));
        Assert.Equal(3.5m, ReportParameterResolver.Convert(any, 3.5m));
    }
}
