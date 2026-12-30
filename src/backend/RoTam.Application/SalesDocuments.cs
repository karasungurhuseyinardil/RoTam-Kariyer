using System.Globalization;

namespace RoTam.Application;

/// <summary>Satıcı. Vergi numarası, adres ve telefon yalnızca satın alan üyeye gösterilir; değerler sunucu ayarından gelir, depoda tutulmaz.</summary>
public sealed record SellerInfo(string Name, string TaxId, string? TaxOffice, string Address, string Phone, string Email)
{
    /// <summary>Mesafeli Sözleşmeler Yönetmeliği m.5/1-b ve c gereği bu alanlar olmadan satış yapılamaz.</summary>
    public bool IsComplete => new[] { Name, TaxId, Address, Phone, Email }.All(v => !string.IsNullOrWhiteSpace(v));
}

public sealed record SalesOrder(string PlanName, string Period, decimal Amount, string Currency, string? BuyerEmail,
    IReadOnlyList<string> Included, IReadOnlyList<string> Unavailable);
public sealed record DocumentSection(string Title, string Text);
public sealed record SalesDocument(string Title, IReadOnlyList<DocumentSection> Sections);

/// <summary>
/// Ön bilgilendirme formu ve mesafeli satış sözleşmesi. Metin değişince <see cref="Version"/> de değişmelidir;
/// eski metni görmüş alıcının onayı kabul edilmez.
/// </summary>
public static class SalesDocuments
{
    public const string Version = "2026-12-30";
    public const int WithdrawalDays = 14;

    public static string PeriodText(string period) => period switch { "yearly" => "1 yıl", "one_time" => "30 gün", _ => "1 ay" };

    public static string PriceText(decimal amount, string currency) =>
        amount.ToString("#,##0.00", CultureInfo.GetCultureInfo("tr-TR")) + " " + (currency == "TRY" ? "TL" : currency);

    /// <summary>Sipariş yoksa metin herkese açıktır; satıcının vergi numarası, adresi ve telefonu yazılmaz.</summary>
    public static IReadOnlyList<SalesDocument> Build(SellerInfo seller, SalesOrder? order)
    {
        var sellerText = order is null
            ? $"Ad veya unvan: {seller.Name}\nE-posta: {seller.Email}\nVergi kimlik numarası, adres ve telefon, satın alma adımında ve alıcıya gönderilen sözleşmede yer alır."
            : $"Ad veya unvan: {seller.Name}\nVergi kimlik numarası: {seller.TaxId}"
            + (string.IsNullOrWhiteSpace(seller.TaxOffice) ? "" : $"\nVergi dairesi: {seller.TaxOffice}")
            + $"\nAdres: {seller.Address}\nTelefon: {seller.Phone}\nE-posta: {seller.Email}";
        var service = order is null
            ? "RoTam Kariyer sitesinde seçilen üyelik paketine süreli erişim. Paketin adı, içeriği, süresi ve fiyatı satın alma adımında bu belgede gösterilir."
            : $"RoTam Kariyer {order.PlanName} üyeliği, {PeriodText(order.Period)} süreli erişim.\nPakette bugün kullanılabilen özellikler: {Join(order.Included)}."
                + (order.Unavailable.Count == 0 ? "" : $"\nPakette adı geçen ancak henüz kullanılamayan özellikler: {Join(order.Unavailable)}. Bu özellikler açılana kadar hizmete dahil değildir ve açılış tarihi taahhüt edilmez.");
        var price = (order is null ? "Toplam fiyat satın alma adımında gösterilir." : $"Toplam fiyat: {PriceText(order.Amount, order.Currency)}.")
            + " Fiyata bütün vergiler dahildir. Kargo veya başka ek ücret yoktur. Ödeme Shopier üzerinden, Shopier'in kabul ettiği kartlarla tek seferde yapılır. Üyelik otomatik yenilenmez, süre bitince yeniden ücret alınmaz.";
        const string delivery = "Hizmet elektronik ortamda sunulur. Üyelik, ödeme doğrulandıktan sonra genellikle birkaç dakika içinde açılır. Açılmazsa satıcının e-posta adresine yazılabilir. Kullanmak için internet bağlantısı ve güncel bir web tarayıcısı yeterlidir.";
        var withdrawal = $"Alıcı, sözleşmenin kurulduğu günden başlayarak {WithdrawalDays} gün içinde gerekçe göstermeden ve ceza ödemeden cayabilir. Üyeliği kullanmaya başlamış olmak bu hakkı ortadan kaldırmaz."
            + $"\nCaymak için {seller.Email} adresine üyelik e-postasını ve cayma isteğini içeren bir ileti göndermek yeterlidir. Aşağıdaki örnek form da kullanılabilir."
            + $"\nÖdemenin tamamı, bildirimin satıcıya ulaşmasından itibaren {WithdrawalDays} gün içinde ödeme yapılan araca, masraf alınmadan ve tek seferde iade edilir. İade yapılınca üyelik kapanır.";
        const string complaints = "Şikâyet ve itirazlar önce satıcının e-posta adresine iletilebilir. Alıcı, Ticaret Bakanlığı'nın her yıl ilan ettiği parasal sınırlar içinde tüketici hakem heyetine, bu sınırların üstünde dava şartı olan arabuluculuğa başvurduktan sonra tüketici mahkemesine başvurabilir.";
        var form = $"Kime: {seller.Name}, {(order is null ? "" : seller.Address + ", ")}{seller.Email}\nRoTam Kariyer üyeliğime ilişkin sözleşmeden cayma hakkımı kullandığımı bildiririm.\nSipariş tarihi:\nÜyelik e-postası:\nAd soyad:\nTarih:";
        var buyer = order?.BuyerEmail is { Length: > 0 } email
            ? $"Üyelik e-postası: {email}. Alıcının ödeme sırasında Shopier'e verdiği ad ve iletişim bilgileri sipariş kaydında yer alır."
            : "RoTam Kariyer üyesi olan ve satın alma adımını tamamlayan kişi.";

        return
        [
            new("Ön bilgilendirme formu",
            [
                new("Satıcı", sellerText), new("Hizmet", service), new("Fiyat ve ödeme", price), new("İfa", delivery),
                new("Cayma hakkı ve iade", withdrawal), new("Şikâyet ve uyuşmazlık", complaints)
            ]),
            new("Mesafeli satış sözleşmesi",
            [
                new("1. Taraflar", "SATICI\n" + sellerText + "\n\nALICI\n" + buyer),
                new("2. Konu", "Bu sözleşme, alıcının elektronik ortamda satın aldığı üyelik hizmetine ilişkin tarafların hak ve yükümlülüklerini 6502 sayılı Tüketicinin Korunması Hakkında Kanun ve Mesafeli Sözleşmeler Yönetmeliği kapsamında düzenler. Ön bilgilendirme formu sözleşmenin ayrılmaz parçasıdır."),
                new("3. Hizmet", service),
                new("4. Fiyat ve ödeme", price),
                new("5. İfa", delivery),
                new("6. Cayma hakkı ve iade", withdrawal),
                new("7. Ayıplı hizmet", "Hizmet hiç sunulmaz, eksik sunulur veya sözleşmeye aykırı sunulursa alıcı Kanun'daki seçimlik haklarını kullanabilir. Cayma süresinin dolması bu hakları ortadan kaldırmaz."),
                new("8. Hizmetin sınırları", "İlanlar üçüncü kişilere aittir. Üyelik; işe alınma, mülakat veya kamuya yerleşme garantisi vermez."),
                new("9. Kayıtlar", "Onaylanan sözleşme metni ve işlem kayıtları en az üç yıl saklanır. Sözleşmenin bir kopyası ödeme doğrulandıktan sonra alıcının üyelik e-postasına gönderilir."),
                new("10. Uyuşmazlık", complaints),
                new("11. Yürürlük", "Sözleşme, alıcının metni onaylayıp ödemeyi tamamlamasıyla kurulur.")
            ]),
            new("Örnek cayma formu", [new("Cayma bildirimi", form)])
        ];
    }

    public static string PlainText(IEnumerable<SalesDocument> documents) => string.Join("\n\n\n", documents.Select(d =>
        d.Title.ToUpper(CultureInfo.GetCultureInfo("tr-TR")) + "\n\n" + string.Join("\n\n", d.Sections.Select(s => s.Title + "\n" + s.Text))));

    private static string Join(IReadOnlyList<string> names) => names.Count == 0 ? "yok" : string.Join(", ", names);
}
