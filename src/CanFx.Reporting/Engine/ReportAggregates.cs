// Engine/ReportAggregates.cs: Özet fonksiyonlarının türü: Distributive, Algebraic, Holistic.
namespace CanFx.Reporting;

/// <summary>Özet fonksiyonunun türü: ara ve genel toplamların parçalardan nasıl bulunabileceği.</summary>
public enum ReportAggregateKind
{
    /// <summary>Parçaların sonucu birleşir (Sum, Count, Min, Max): veritabanında gruplanıp birleştirilebilir.</summary>
    Distributive,

    /// <summary>Sabit boyutlu ara durumdan hesaplanır (Average = Σ/n, varyans = n, Σx, Σx²): veritabanında hesaplanabilir.</summary>
    Algebraic,

    /// <summary>Tüm değerler gerekir (ortanca, yüzdelik, farklı sayısı, ilk/son): satırlar okunup bellekte hesaplanır.</summary>
    Holistic,
}

public static class ReportAggregates
{
    public static ReportAggregateKind KindOf(ReportAggregate aggregate) => aggregate switch
    {
        ReportAggregate.Sum or ReportAggregate.Count or ReportAggregate.Min or ReportAggregate.Max => ReportAggregateKind.Distributive,
        ReportAggregate.Average or ReportAggregate.StdDev or ReportAggregate.StdDevP or ReportAggregate.Var or ReportAggregate.VarP => ReportAggregateKind.Algebraic,
        _ => ReportAggregateKind.Holistic,
    };
}
