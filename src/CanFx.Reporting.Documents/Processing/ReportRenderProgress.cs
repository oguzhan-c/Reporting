// Processing/ReportRenderProgress.cs: belge üretiminin ilerlemesi (görüntüleyicide "Sayfa N hazırlanıyor").
namespace CanFx.Reporting.Documents;

/// <summary>
/// Belge üretiminin ilerlemesi: o ana kadarki sayfa sayısı ve yerleştirilen bant sayısı / toplam. İçindekiler olan raporda
/// sayfalama birkaç geçiş yapar (<see cref="Pass"/>, 1'den).
/// </summary>
/// <param name="Pages">Üretilen sayfa sayısı.</param>
/// <param name="Done">Yerleştirilen bant örneği.</param>
/// <param name="Total">Toplam bant örneği.</param>
public sealed record ReportRenderProgress(int Pages, int Done, int Total)
{
    /// <summary>Sayfalama geçişi (1'den; içindekiler için en çok 3).</summary>
    public int Pass { get; init; } = 1;
}
