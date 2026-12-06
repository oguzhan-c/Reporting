#!/usr/bin/env python3
"""Gömülü rapor şablonlarını (.cfxtemplate) üretir: python3 tools/gen_templates.py
Şablonlar elle de düzenlenebilir; bu betik yeni şablon eklerken tekrarı azaltmak içindir."""
import json, pathlib

OUT = pathlib.Path(__file__).resolve().parent.parent / "src/CanFx.Reporting.Documents/Templates"
BLUE, GRAY, LIGHT = "#1F4E79", "#6B7280", "#F3F6FA"


def slot(name, caption, type=None, hints=(), description=None):
    s = {"name": name, "caption": caption}
    if description: s["description"] = description
    if type: s["type"] = type
    s["hints"] = list(hints)
    return s


def text(x, y, w, h, t, **o):
    d = {"type": "text", "text": t, "x": x, "y": y, "width": w, "height": h}
    d.update(o)
    return d


def line(x, y, w, color="#CBD5E1", thickness=0.3):
    return {"type": "line", "x": x, "y": y, "width": w, "height": 0, "color": color, "thickness": thickness}


def rect(x, y, w, h, fill=None, border="#CBD5E1", bw=0.3):
    d = {"type": "rectangle", "x": x, "y": y, "width": w, "height": h, "borderColor": border, "borderWidth": bw}
    if fill: d["fill"] = fill
    return d


def band(h, items, **o):
    d = {"height": h, "items": items}
    d.update(o)
    return d


def header_cells(cols, y=0, h=6, bg=BLUE):
    """cols: [(slot, x, w, align)] -> başlık hücreleri ([$slot.caption])."""
    return [text(x, y, w, h, f"[${s}.caption]", bold=True, background=bg, color="#FFFFFF", align=a) for s, x, w, a in cols]


def value_cells(cols, fmt=None, y=0, h=6):
    out = []
    for s, x, w, a, *f in cols:
        o = {"align": a}
        if f and f[0]: o["format"] = f[0]
        out.append(text(x, y, w, h, f"{{[${s}]}}", **o))
    return out


def page_footer(w=180):
    return band(6, [{"type": "pageinfo", "x": w - 50, "y": 0, "width": 50, "height": 6, "kind": "NumberOfTotal", "align": "Right"}])


def save(name, title, category, description, slots, document):
    t = {"name": name, "title": title, "category": category, "description": description, "slots": slots, "document": document}
    (OUT / f"{name}.cfxtemplate").write_text(json.dumps(t, ensure_ascii=False, indent=2), encoding="utf-8")


A4 = {"size": "A4", "orientation": "Portrait"}
LAND = {"size": "A4", "orientation": "Landscape"}
ZEBRA = {"zebra": {"background": LIGHT}}

# ------------------------------------------------------------------ Fatura
save("Fatura", "Fatura", "Belge",
     "Her belge ayrı sayfada: firma ve belge bilgisi, kalemler ve genel toplam (fatura, sipariş, irsaliye).",
     [slot("belgeNo", "Belge numarası alanı", None, ["invoiceno", "faturano", "belgeno", "orderid", "fatura", "belge", "number", "no", "id"]),
      slot("tarih", "Belge tarihi alanı", "Date", ["invoicedate", "orderdate", "date", "tarih"]),
      slot("taraf", "Müşteri alanı", "String", ["customername", "customer", "musteri", "company", "firma", "cari"]),
      slot("adres", "Adres alanı", "String", ["address", "adres", "city", "sehir"], "Müşteri adresi (ya da şehir)."),
      slot("urun", "Kalem açıklaması alanı", "String", ["productname", "product", "urun", "description", "aciklama", "name", "ad"]),
      slot("miktar", "Miktar alanı", "Number", ["quantity", "miktar", "adet", "qty"]),
      slot("birimFiyat", "Birim fiyat alanı", "Number", ["unitprice", "birimfiyat", "price", "fiyat"]),
      slot("tutar", "Kalem tutarı alanı", "Number", ["linetotal", "tutar", "amount", "total"])],
     {"page": A4,
      "pageHeader": band(8, header_cells([("urun", 0, 80, "Left"), ("miktar", 80, 25, "Right"), ("birimFiyat", 105, 35, "Right"), ("tutar", 140, 40, "Right")], y=1)),
      "groups": [{"expression": "[$belgeNo]", "pageBreakBefore": True,
                  "header": band(28, [text(0, 0, 100, 10, "[$$title]", fontSize=20, bold=True, color=BLUE),
                                      text(110, 0, 70, 6, "[$belgeNo.caption]: {[$belgeNo]}", align="Right", bold=True),
                                      text(110, 6, 70, 6, "{[$tarih]}", align="Right", format="d", color=GRAY),
                                      text(0, 13, 100, 6, "{[$taraf]}", bold=True, fontSize=11),
                                      text(0, 19, 100, 6, "{[$adres]}", color=GRAY),
                                      line(0, 26.5, 180, BLUE, 0.6)]),
                  "footer": band(12, [line(100, 1, 80, BLUE, 0.6),
                                      text(100, 3, 40, 7, "Genel toplam", bold=True, fontSize=11),
                                      text(140, 3, 40, 7, "{Sum([$tutar])}", align="Right", bold=True, fontSize=11, format="N2")])}],
      "styles": ZEBRA,
      "detail": band(6, value_cells([("urun", 0, 80, "Left"), ("miktar", 80, 25, "Right", "N0"), ("birimFiyat", 105, 35, "Right", "N2"), ("tutar", 140, 40, "Right", "N2")]), evenStyle="zebra"),
      "pageFooter": page_footer()})

# ------------------------------------------------------------------ Fiş (80 mm rulo, fiş / termal yazıcı)
RW = 74  # 80 mm rulo, 3 mm kenar boşluğu
save("Fis", "Fiş (80 mm rulo)", "Belge",
     "Fiş ve termal yazıcılar için 80 mm rulo kağıt: her belge ayrı fiş; kalemler, adet ve tutar, altta toplam. Sayfa içeriğe göre uzar.",
     [slot("belgeNo", "Fiş numarası alanı", None, ["receiptno", "fisno", "invoiceno", "belgeno", "orderid", "fis", "belge", "number", "no", "id"]),
      slot("tarih", "Tarih alanı", "Date", ["orderdate", "invoicedate", "date", "tarih"]),
      slot("urun", "Ürün alanı", "String", ["productname", "product", "urun", "description", "aciklama", "name", "ad"]),
      slot("miktar", "Adet alanı", "Number", ["quantity", "miktar", "adet", "qty"]),
      slot("tutar", "Tutar alanı", "Number", ["linetotal", "tutar", "amount", "total"])],
     {"page": {"size": "Custom", "width": 80, "height": 200, "orientation": "Portrait", "rollPaper": True,
               "marginLeft": 3, "marginRight": 3, "marginTop": 3, "marginBottom": 3},
      "groups": [{"expression": "[$belgeNo]", "pageBreakBefore": True,
                  "header": band(24, [text(0, 0, RW, 7, "[$$title]", fontSize=13, bold=True, align="Center"),
                                      text(0, 8, 40, 5, "[$belgeNo.caption]: {[$belgeNo]}", fontSize=8),
                                      text(40, 8, RW - 40, 5, "{[$tarih]}", fontSize=8, align="Right", format="g"),
                                      line(0, 14.5, RW, "#000000", 0.3),
                                      text(0, 16, 42, 5, "[$urun.caption]", fontSize=8, bold=True),
                                      text(42, 16, 10, 5, "[$miktar.caption]", fontSize=8, bold=True, align="Right"),
                                      text(52, 16, RW - 52, 5, "[$tutar.caption]", fontSize=8, bold=True, align="Right"),
                                      line(0, 22.5, RW, "#000000", 0.3)]),
                  "footer": band(22, [line(0, 1, RW, "#000000", 0.3),
                                      text(0, 3, 34, 7, "TOPLAM", bold=True, fontSize=12),
                                      text(34, 3, RW - 34, 7, "{Sum([$tutar])}", align="Right", bold=True, fontSize=12, format="N2"),
                                      text(0, 13, RW, 5, "Teşekkür ederiz", fontSize=8, align="Center")])}],
      "detail": band(5, [text(0, 0, 42, 5, "{[$urun]}", fontSize=8, canGrow=True),
                         text(42, 0, 10, 5, "{[$miktar]}", fontSize=8, align="Right", format="N0"),
                         text(52, 0, RW - 52, 5, "{[$tutar]}", fontSize=8, align="Right", format="N2")])})

# ------------------------------------------------------------------ Ürün listesi (2 sütunlu kartlar)
save("UrunKartlari", "Ürün kartları", "Katalog",
     "İki sütunlu katalog: her ürün bir kart (ad, kategori, açıklama ve fiyat).",
     [slot("ad", "Ürün adı alanı", "String", ["productname", "product", "urun", "name", "ad", "title"]),
      slot("kategori", "Kategori alanı", "String", ["categoryname", "category", "kategori", "group"]),
      slot("aciklama", "Açıklama alanı", "String", ["description", "aciklama", "quantityperunit", "detail"]),
      slot("fiyat", "Fiyat alanı", "Number", ["unitprice", "price", "fiyat", "birimfiyat"])],
     {"page": A4,
      "reportHeader": band(14, [text(0, 0, 180, 10, "[$$title]", fontSize=18, bold=True, color=BLUE), line(0, 11.5, 180, BLUE, 0.6)]),
      "detail": band(24, [rect(0, 0, 86, 22, fill="#FFFFFF"),
                          text(3, 2, 56, 6, "{[$ad]}", bold=True, fontSize=11),
                          text(3, 8, 56, 5, "{[$kategori]}", color=GRAY),
                          text(3, 13, 56, 8, "{[$aciklama]}", fontSize=8),
                          text(58, 2, 26, 8, "{[$fiyat]}", align="Right", bold=True, fontSize=13, color=BLUE, format="N2")],
                  columnCount=2, columnSpacing=8, keepTogether=True),
      "pageFooter": page_footer()})

# ------------------------------------------------------------------ Etiket (3 sütun, barkodlu)
save("FiyatEtiketi", "Fiyat etiketi", "Etiket",
     "Üç sütunlu raf etiketi: ürün adı, barkod ve fiyat (A4 etiket kâğıdına yazdırılır).",
     [slot("ad", "Ürün adı alanı", "String", ["productname", "product", "urun", "name", "ad"]),
      slot("kod", "Barkod / stok kodu alanı", None, ["barcode", "barkod", "sku", "code", "kod", "productid", "id"], "Barkoda çevrilecek değer."),
      slot("fiyat", "Fiyat alanı", "Number", ["unitprice", "price", "fiyat", "birimfiyat"])],
     {"page": {"size": "A4", "orientation": "Portrait", "marginLeft": 10, "marginRight": 10, "marginTop": 10, "marginBottom": 10},
      "detail": band(34, [rect(0, 0, 60, 32),
                          text(2, 2, 56, 6, "{[$ad]}", bold=True, fontSize=9),
                          {"type": "barcode", "symbology": "Code128", "text": "{[$kod]}", "x": 2, "y": 9, "width": 56, "height": 12, "fontSize": 7},
                          text(2, 22, 56, 8, "{[$fiyat]}", align="Right", bold=True, fontSize=16, format="N2")],
                  columnCount=3, columnSpacing=4, keepTogether=True)})

# ------------------------------------------------------------------ Rozet / kartvizit
save("Rozet", "Rozet / kartvizit", "Etiket",
     "İki sütunlu kişi kartı: ad, unvan, firma, iletişim ve QR kodu (rozet, kartvizit, yaka kartı).",
     [slot("ad", "Ad soyad alanı", "String", ["fullname", "name", "adsoyad", "contactname", "employeename", "ad"]),
      slot("unvan", "Unvan alanı", "String", ["title", "unvan", "jobtitle", "position", "gorev"]),
      slot("firma", "Firma alanı", "String", ["company", "firma", "companyname", "organization", "department"]),
      slot("telefon", "Telefon alanı", "String", ["phone", "telefon", "tel", "mobile", "gsm"]),
      slot("eposta", "E-posta alanı", "String", ["email", "eposta", "mail"], "QR koduna da yazılır.")],
     {"page": {"size": "A4", "orientation": "Portrait", "marginLeft": 12, "marginRight": 12, "marginTop": 12, "marginBottom": 12},
      "detail": band(52, [rect(0, 0, 90, 48, fill="#FFFFFF", border=BLUE, bw=0.5),
                          rect(0, 0, 90, 4, fill=BLUE, border=BLUE),
                          text(5, 8, 55, 8, "{[$ad]}", bold=True, fontSize=15, color=BLUE),
                          text(5, 17, 55, 5, "{[$unvan]}", color=GRAY),
                          text(5, 24, 55, 5, "{[$firma]}", bold=True),
                          text(5, 33, 55, 5, "{[$telefon]}", fontSize=9),
                          text(5, 39, 55, 5, "{[$eposta]}", fontSize=9),
                          {"type": "barcode", "symbology": "QRCode", "text": "MAILTO:{[$eposta]}", "x": 62, "y": 12, "width": 24, "height": 24}],
                  columnCount=2, columnSpacing=6, keepTogether=True)})

# ------------------------------------------------------------------ Dikey (kayıt kartı)
fields = [(f"alan{i}", f"{i}. alan") for i in range(1, 7)]
save("KayitKarti", "Kayıt kartı (dikey)", "Belge",
     "Her kayıt ayrı sayfada, alt alta 'başlık: değer' çiftleri (özlük kartı, ürün kartı, müşteri kartı). Altı alan.",
     [slot("baslik", "Kayıt başlığı alanı", "String", ["fullname", "name", "title", "productname", "companyname", "customername", "ad"], "Sayfanın büyük başlığı.")]
     + [slot(n, c, None, [], "Kartta gösterilecek alan.") for n, c in fields],
     {"page": A4,
      "detail": band(100, [text(0, 0, 180, 10, "{[$baslik]}", fontSize=18, bold=True, color=BLUE), line(0, 11.5, 180, BLUE, 0.6)]
                      + [i for k, (n, _) in enumerate(fields) for i in (text(0, 16 + k * 10, 55, 8, f"[${n}.caption]", bold=True, color=GRAY),
                                                                         text(58, 16 + k * 10, 122, 8, f"{{[${n}]}}"),
                                                                         line(0, 24.5 + k * 10, 180))],
                  pageBreakAfter=True),
      "pageFooter": page_footer()})

# ------------------------------------------------------------------ Menü
save("Menu", "Menü", "Katalog",
     "Kategorilere ayrılmış fiyat listesi: kategori başlığı, ürün adı, açıklama ve sağda fiyat (restoran menüsü, fiyat listesi).",
     [slot("kategori", "Kategori alanı", "String", ["categoryname", "category", "kategori", "group", "grup"]),
      slot("ad", "Ürün adı alanı", "String", ["productname", "product", "urun", "name", "ad"]),
      slot("aciklama", "Açıklama alanı", "String", ["description", "aciklama", "quantityperunit", "detail"]),
      slot("fiyat", "Fiyat alanı", "Number", ["unitprice", "price", "fiyat", "birimfiyat"])],
     {"page": A4,
      "reportHeader": band(20, [text(0, 2, 180, 12, "[$$title]", fontSize=26, bold=True, color=BLUE, align="Center"), line(60, 17, 60, BLUE, 0.8)]),
      "groups": [{"expression": "[$kategori]", "keepTogether": True,
                  "header": band(14, [text(0, 4, 180, 8, "{[$kategori]}", fontSize=14, bold=True, color=BLUE), line(0, 12.5, 180, BLUE, 0.4)])}],
      "detail": band(11, [text(0, 0, 140, 6, "{[$ad]}", bold=True),
                          text(0, 5.5, 140, 5, "{[$aciklama]}", fontSize=8, color=GRAY),
                          text(140, 0, 40, 6, "{[$fiyat]}", align="Right", bold=True, format="N2")]),
      "pageFooter": page_footer()})

# ------------------------------------------------------------------ Bilanço (iki düzeyli gruplama)
save("Bilanco", "Bilanço / mizan", "Mali",
     "İki düzeyli toplamlı tablo: tür (ör. aktif / pasif), alt grup ve hesaplar; her düzeyde ara toplam ve genel toplam.",
     [slot("tur", "Ana grup alanı", "String", ["type", "tur", "class", "sinif", "kind"], "Ör. Aktif / Pasif."),
      slot("grup", "Alt grup alanı", "String", ["group", "grup", "category", "kategori", "accountgroup"]),
      slot("hesap", "Hesap alanı", "String", ["account", "hesap", "name", "ad", "description", "aciklama"]),
      slot("tutar", "Tutar alanı", "Number", ["amount", "tutar", "balance", "bakiye", "total"])],
     {"page": A4,
      "reportHeader": band(14, [text(0, 0, 180, 10, "[$$title]", fontSize=18, bold=True, color=BLUE)]),
      "pageHeader": band(8, header_cells([("hesap", 0, 130, "Left"), ("tutar", 130, 50, "Right")], y=1)),
      "groups": [{"expression": "[$tur]",
                  "header": band(9, [text(0, 1, 180, 7, "{[$tur]}", bold=True, fontSize=12, color=BLUE, background="#E8EFF8")]),
                  "footer": band(9, [text(0, 1, 130, 7, "{[$tur]} toplamı", bold=True), text(130, 1, 50, 7, "{Sum([$tutar])}", bold=True, align="Right", format="N2")])},
                 {"expression": "[$grup]",
                  "header": band(7, [text(4, 0.5, 176, 6, "{[$grup]}", bold=True)]),
                  "footer": band(7, [text(4, 0.5, 126, 6, "{[$grup]} ara toplam", italic=True), text(130, 0.5, 50, 6, "{Sum([$tutar])}", italic=True, align="Right", format="N2")])}],
      "detail": band(6, [text(8, 0, 122, 6, "{[$hesap]}"), text(130, 0, 50, 6, "{[$tutar]}", align="Right", format="N2")]),
      "reportFooter": band(10, [line(0, 1, 180, BLUE, 0.6), text(0, 3, 130, 6, "Genel toplam", bold=True), text(130, 3, 50, 6, "{Sum([$tutar])}", bold=True, align="Right", format="N2")]),
      "pageFooter": page_footer()})

# ------------------------------------------------------------------ Hesap ekstresi
save("Ekstre", "Hesap ekstresi", "Mali",
     "Hesap başına ayrı sayfada hareketler: tarih, açıklama, borç, alacak ve hesap toplamı (cari ekstre, banka ekstresi).",
     [slot("hesap", "Hesap / müşteri alanı", "String", ["customername", "customer", "account", "hesap", "musteri", "cari", "company"]),
      slot("tarih", "Hareket tarihi alanı", "Date", ["date", "tarih", "orderdate", "transactiondate"]),
      slot("aciklama", "Açıklama alanı", "String", ["description", "aciklama", "memo", "name", "ad"]),
      slot("borc", "Borç alanı", "Number", ["debit", "borc", "amount", "tutar", "total"]),
      slot("alacak", "Alacak alanı", "Number", ["credit", "alacak", "paid", "odeme", "payment"])],
     {"page": A4,
      "pageHeader": band(8, header_cells([("tarih", 0, 28, "Left"), ("aciklama", 28, 78, "Left"), ("borc", 106, 37, "Right"), ("alacak", 143, 37, "Right")], y=1)),
      "groups": [{"expression": "[$hesap]", "pageBreakBefore": True,
                  "header": band(16, [text(0, 0, 180, 9, "[$$title]", fontSize=16, bold=True, color=BLUE), text(0, 9, 180, 6, "[$hesap.caption]: {[$hesap]}", bold=True)]),
                  "footer": band(10, [line(0, 1, 180, BLUE, 0.6), text(28, 3, 78, 6, "Toplam", bold=True),
                                      text(106, 3, 37, 6, "{Sum([$borc])}", bold=True, align="Right", format="N2"),
                                      text(143, 3, 37, 6, "{Sum([$alacak])}", bold=True, align="Right", format="N2")])}],
      "styles": ZEBRA,
      "detail": band(6, [text(0, 0, 28, 6, "{[$tarih]}", format="d"), text(28, 0, 78, 6, "{[$aciklama]}"),
                         text(106, 0, 37, 6, "{[$borc]}", align="Right", format="N2"), text(143, 0, 37, 6, "{[$alacak]}", align="Right", format="N2")],
                 evenStyle="zebra"),
      "pageFooter": page_footer()})

# ------------------------------------------------------------------ Mektup (posta birleştirme)
save("Mektup", "Mektup (posta birleştirme)", "Belge",
     "Her kayıt için ayrı mektup: alıcı adresi, konu ve kişiye özel hitap; gövde metni rapor üretildikten sonra düzenlenir.",
     [slot("ad", "Alıcı adı alanı", "String", ["contactname", "customername", "fullname", "name", "ad", "musteri"]),
      slot("adres", "Adres alanı", "String", ["address", "adres"]),
      slot("sehir", "Şehir alanı", "String", ["city", "sehir", "region"]),
      slot("konu", "Konu alanı", "String", ["subject", "konu", "title", "baslik", "description"], "Boş bırakmak için konu olarak ad alanını da seçebilirsin.")],
     {"page": {"size": "A4", "orientation": "Portrait", "marginLeft": 25, "marginRight": 25, "marginTop": 25, "marginBottom": 20},
      "detail": band(200, [text(0, 0, 130, 6, "{[$ad]}", bold=True), text(0, 6, 130, 6, "{[$adres]}"), text(0, 12, 130, 6, "{[$sehir]}"),
                           text(0, 36, 130, 7, "Konu: {[$konu]}", bold=True),
                           text(0, 52, 130, 6, "Sayın {[$ad]},"),
                           {"type": "richtext", "x": 0, "y": 62, "width": 130, "height": 60, "fontSize": 11,
                            "text": "Bu mektup, {[$ad]} için hazırlanmıştır.<br><br>Metni raporu oluşturduktan sonra tasarımcıda düzenleyebilirsin.<br><br>Saygılarımızla,"}],
                  pageBreakAfter=True)})

# ================================================================== E-POSTA ŞABLONLARI
# Dar sayfa (140 mm), tek kayıt = tek ileti; HTML olarak dışa aktarılıp ileti gövdesi yapılır.
EM_PAGE = {"size": "Custom", "orientation": "Portrait", "width": 160, "height": 200, "marginLeft": 10, "marginRight": 10, "marginTop": 10, "marginBottom": 10}
W = 140


def email(name, title, desc, slots, items, height=150):
    save(name, title, "E-posta", desc, slots,
         {"page": EM_PAGE, "detail": band(height, items, pageBreakAfter=True)})


def button(y, label_slot_text, url_expr):
    return [rect(0, y, 50, 10, fill=BLUE, border=BLUE),
            text(0, y + 1.5, 50, 7, label_slot_text, align="Center", bold=True, color="#FFFFFF", url=url_expr)]


email("EpostaBildirim", "E-posta: bildirim", "Genel bildirim iletisi: başlık, kişiye özel selam, ileti metni ve bağlantı düğmesi.",
      [slot("ad", "Alıcı adı alanı", "String", ["name", "fullname", "ad", "customername", "username", "contactname"]),
       slot("baslik", "İleti başlığı alanı", "String", ["subject", "title", "baslik", "konu"]),
       slot("mesaj", "İleti metni alanı", "String", ["message", "mesaj", "body", "text", "description", "aciklama"]),
       slot("baglanti", "Bağlantı alanı", "String", ["url", "link", "baglanti", "href"], "Düğmenin açacağı adres.")],
      [rect(0, 0, W, 4, fill=BLUE, border=BLUE),
       text(0, 12, W, 10, "{[$baslik]}", fontSize=18, bold=True, color=BLUE),
       text(0, 28, W, 6, "Merhaba {[$ad]},"),
       {"type": "richtext", "x": 0, "y": 38, "width": W, "height": 40, "fontSize": 11, "text": "{[$mesaj]}"}]
      + button(86, "Görüntüle", "{[$baglanti]}")
      + [line(0, 108, W), text(0, 111, W, 5, "Bu ileti otomatik gönderilmiştir.", fontSize=8, color=GRAY)])

email("EpostaHosgeldin", "E-posta: hoş geldin", "Yeni üyelik iletisi: karşılama, hesap e-postası ve başlangıç bağlantısı.",
      [slot("ad", "Kullanıcı adı alanı", "String", ["name", "fullname", "ad", "username", "customername"]),
       slot("eposta", "E-posta alanı", "String", ["email", "eposta", "mail"]),
       slot("baglanti", "Başlangıç bağlantısı alanı", "String", ["url", "link", "baglanti", "href"])],
      [rect(0, 0, W, 4, fill=BLUE, border=BLUE),
       text(0, 12, W, 12, "Hoş geldin, {[$ad]}!", fontSize=20, bold=True, color=BLUE),
       text(0, 30, W, 6, "Hesabın {[$eposta]} adresiyle oluşturuldu."),
       text(0, 38, W, 12, "Başlamak için aşağıdaki düğmeye tıkla; ilk adımlar seni bekliyor.", color=GRAY)]
      + button(58, "Başla", "{[$baglanti]}")
      + [line(0, 80, W), text(0, 83, W, 5, "Bu iletiyi sen istemediysen dikkate alma.", fontSize=8, color=GRAY)], 100)

email("EpostaSifreSifirlama", "E-posta: şifre sıfırlama", "Şifre sıfırlama bağlantısı: selam, geçerlilik süresi ve düğme.",
      [slot("ad", "Kullanıcı adı alanı", "String", ["name", "fullname", "ad", "username"]),
       slot("baglanti", "Sıfırlama bağlantısı alanı", "String", ["url", "link", "baglanti", "href", "resetlink"]),
       slot("sure", "Geçerlilik süresi alanı", None, ["expires", "expiry", "sure", "validity", "minutes"], "Örn. '30 dakika' ya da son kullanma saati.")],
      [rect(0, 0, W, 4, fill=BLUE, border=BLUE),
       text(0, 12, W, 10, "Şifre sıfırlama", fontSize=18, bold=True, color=BLUE),
       text(0, 28, W, 6, "Merhaba {[$ad]},"),
       text(0, 36, W, 12, "Şifreni sıfırlamak için aşağıdaki düğmeyi kullan. Bağlantı {[$sure]} geçerlidir.")]
      + button(56, "Şifremi sıfırla", "{[$baglanti]}")
      + [line(0, 78, W), text(0, 81, W, 10, "Bu isteği sen yapmadıysan bu iletiyi silebilirsin; şifren değişmez.", fontSize=8, color=GRAY)], 100)

email("EpostaFatura", "E-posta: fatura bildirimi", "Fatura iletisi: belge numarası, tutar, vade ve görüntüleme bağlantısı.",
      [slot("musteri", "Müşteri alanı", "String", ["customername", "customer", "musteri", "company", "firma", "name"]),
       slot("belgeNo", "Fatura numarası alanı", None, ["invoiceno", "faturano", "belgeno", "orderid", "fatura", "number", "id"]),
       slot("tutar", "Tutar alanı", "Number", ["amount", "tutar", "total", "linetotal"]),
       slot("vade", "Vade tarihi alanı", "Date", ["duedate", "vade", "requireddate", "date", "tarih"]),
       slot("baglanti", "Fatura bağlantısı alanı", "String", ["url", "link", "baglanti", "href"])],
      [rect(0, 0, W, 4, fill=BLUE, border=BLUE),
       text(0, 12, W, 10, "Faturanız hazır", fontSize=18, bold=True, color=BLUE),
       text(0, 28, W, 6, "Sayın {[$musteri]},"),
       rect(0, 38, W, 30, fill=LIGHT),
       text(5, 41, 60, 6, "[$belgeNo.caption]", color=GRAY), text(70, 41, 65, 6, "{[$belgeNo]}", bold=True, align="Right"),
       text(5, 49, 60, 6, "[$tutar.caption]", color=GRAY), text(70, 49, 65, 6, "{[$tutar]}", bold=True, align="Right", format="N2"),
       text(5, 57, 60, 6, "[$vade.caption]", color=GRAY), text(70, 57, 65, 6, "{[$vade]}", bold=True, align="Right", format="d")]
      + button(76, "Faturayı görüntüle", "{[$baglanti]}")
      + [line(0, 98, W), text(0, 101, W, 5, "Sorularınız için bu iletiyi yanıtlayabilirsiniz.", fontSize=8, color=GRAY)], 120)

email("EpostaDuyuru", "E-posta: duyuru / bülten", "Duyuru ya da bülten: görsel, başlık, özet ve devamını okuma bağlantısı.",
      [slot("baslik", "Başlık alanı", "String", ["title", "baslik", "subject", "konu", "name", "ad"]),
       slot("ozet", "Özet alanı", "String", ["summary", "ozet", "description", "aciklama", "message", "mesaj", "body"]),
       slot("gorsel", "Görsel alanı", None, ["image", "gorsel", "photo", "picture", "resim", "logo"], "byte[] ya da base64 görsel."),
       slot("baglanti", "Bağlantı alanı", "String", ["url", "link", "baglanti", "href"])],
      [rect(0, 0, W, 4, fill=BLUE, border=BLUE),
       {"type": "image", "source": "[$gorsel]", "x": 0, "y": 8, "width": W, "height": 50, "sizing": "Zoom"},
       text(0, 64, W, 10, "{[$baslik]}", fontSize=18, bold=True, color=BLUE),
       {"type": "richtext", "x": 0, "y": 78, "width": W, "height": 30, "fontSize": 11, "text": "{[$ozet]}"}]
      + button(112, "Devamını oku", "{[$baglanti]}")
      + [line(0, 134, W), text(0, 137, W, 5, "Bültenden çıkmak için bu iletiyi yanıtlayın.", fontSize=8, color=GRAY)], 150)

# ================================================================== STOK RAPORLARI
RED, GREEN = "#B42318", "#067647"


def title_band(sub=None, w=180):
    items = [text(0, 0, w, 10, "[$$title]", fontSize=18, bold=True, color=BLUE)]
    if sub: items.append(text(0, 10, w, 5, sub, color=GRAY, fontSize=8))
    items.append(line(0, 16.5 if sub else 11.5, w, BLUE, 0.6))
    return band(19 if sub else 14, items)


PRINTED = "Basım: {Today():d}"

# ------------------------------------------------------------------ Stok hareket (stok defteri)
save("StokHareket", "Stok hareketleri", "Stok",
     "Ürün başına giriş / çıkış hareketleri ve her satırda yürüyen bakiye; ürün sonunda toplam giriş, çıkış ve kalan (stok defteri, depo ekstresi).",
     [slot("urun", "Ürün / stok alanı", "String", ["productname", "product", "urun", "stok", "stockname", "item", "malzeme", "name", "ad"]),
      slot("tarih", "Hareket tarihi alanı", "Date", ["movementdate", "transactiondate", "date", "tarih"]),
      slot("belgeNo", "Belge / fiş numarası alanı", None, ["documentno", "belgeno", "fisno", "voucherno", "receiptno", "reference", "number", "no"]),
      slot("aciklama", "Hareket türü / açıklama alanı", "String", ["movementtype", "hareketturu", "type", "tur", "description", "aciklama", "warehouse", "depo"], "Örn. Alış, Satış, Transfer, Sayım farkı."),
      slot("giris", "Giriş miktarı alanı", "Number", ["inquantity", "quantityin", "giris", "girismiktari", "received", "in"]),
      slot("cikis", "Çıkış miktarı alanı", "Number", ["outquantity", "quantityout", "cikis", "cikismiktari", "issued", "out"])],
     {"page": A4,
      "reportHeader": title_band(PRINTED),
      "pageHeader": band(8, header_cells([("tarih", 0, 24, "Left"), ("belgeNo", 24, 30, "Left"), ("aciklama", 54, 48, "Left"), ("giris", 102, 26, "Right"), ("cikis", 128, 26, "Right")], y=1)
                    + [text(154, 1, 26, 6, "Bakiye", bold=True, background=BLUE, color="#FFFFFF", align="Right")]),
      "groups": [{"expression": "[$urun]", "keepTogether": False,
                  "header": band(9, [text(0, 1.5, 180, 7, "{[$urun]}", bold=True, fontSize=11, color=BLUE, background="#E8EFF8")]),
                  "footer": band(11, [line(0, 0.5, 180, BLUE, 0.4),
                                      text(54, 2, 48, 6, "{Count()} hareket", color=GRAY),
                                      text(102, 2, 26, 6, "{Sum([$giris])}", bold=True, align="Right", format="N2", color=GREEN),
                                      text(128, 2, 26, 6, "{Sum([$cikis])}", bold=True, align="Right", format="N2", color=RED),
                                      text(154, 2, 26, 6, "{Sum([$giris]) - Sum([$cikis])}", bold=True, align="Right", format="N2")])}],
      "styles": ZEBRA,
      "detail": band(6, [text(0, 0, 24, 6, "{[$tarih]}", format="d"), text(24, 0, 30, 6, "{[$belgeNo]}"), text(54, 0, 48, 6, "{[$aciklama]}"),
                         text(102, 0, 26, 6, "{[$giris]}", align="Right", format="N2"), text(128, 0, 26, 6, "{[$cikis]}", align="Right", format="N2"),
                         text(154, 0, 26, 6, "{RunningSum([$giris] - [$cikis])}", align="Right", format="N2", bold=True)],
                 evenStyle="zebra"),
      "pageFooter": page_footer()})

# ------------------------------------------------------------------ Stok durum (envanter değeri)
save("StokDurum", "Stok durumu", "Stok",
     "Depo ya da kategoriye göre eldeki miktar, birim maliyet ve stok değeri; grup ve genel toplamla (envanter, stok bakiye raporu).",
     [slot("grup", "Depo / kategori alanı", "String", ["warehouse", "depo", "categoryname", "category", "kategori", "group", "grup"]),
      slot("kod", "Stok kodu alanı", None, ["sku", "stockcode", "stokkodu", "productcode", "code", "kod", "barcode", "barkod"]),
      slot("ad", "Ürün adı alanı", "String", ["productname", "product", "urun", "stockname", "name", "ad"]),
      slot("miktar", "Eldeki miktar alanı", "Number", ["unitsinstock", "stock", "stok", "onhand", "quantity", "miktar", "bakiye", "balance"]),
      slot("maliyet", "Birim maliyet / fiyat alanı", "Number", ["unitcost", "cost", "maliyet", "unitprice", "price", "fiyat", "birimfiyat"])],
     {"page": A4,
      "reportHeader": title_band(PRINTED),
      "pageHeader": band(8, header_cells([("kod", 0, 30, "Left"), ("ad", 30, 66, "Left"), ("miktar", 96, 26, "Right"), ("maliyet", 122, 28, "Right")], y=1)
                    + [text(150, 1, 30, 6, "Stok değeri", bold=True, background=BLUE, color="#FFFFFF", align="Right")]),
      "groups": [{"expression": "[$grup]",
                  "header": band(9, [text(0, 1.5, 180, 7, "{[$grup]}", bold=True, fontSize=11, color=BLUE, background="#E8EFF8")]),
                  "footer": band(9, [text(30, 1, 66, 6, "{[$grup]} toplamı ({Count()} kalem)", italic=True),
                                     text(96, 1, 26, 6, "{Sum([$miktar])}", italic=True, align="Right", format="N2"),
                                     text(150, 1, 30, 6, "{Sum([$miktar] * [$maliyet])}", bold=True, align="Right", format="N2")])}],
      "styles": ZEBRA,
      "detail": band(6, [text(0, 0, 30, 6, "{[$kod]}"), text(30, 0, 66, 6, "{[$ad]}"),
                         text(96, 0, 26, 6, "{[$miktar]}", align="Right", format="N2"), text(122, 0, 28, 6, "{[$maliyet]}", align="Right", format="N2"),
                         text(150, 0, 30, 6, "{[$miktar] * [$maliyet]}", align="Right", format="N2")],
                 evenStyle="zebra"),
      "reportFooter": band(10, [line(0, 1, 180, BLUE, 0.6), text(30, 3, 66, 6, "Genel toplam", bold=True),
                                text(150, 3, 30, 6, "{Sum([$miktar] * [$maliyet])}", bold=True, align="Right", format="N2")]),
      "pageFooter": page_footer()})

# ------------------------------------------------------------------ Kritik stok (sipariş önerisi)
save("KritikStok", "Kritik stok", "Stok",
     "Eldeki miktarı asgari düzeyle karşılaştırır: eksik miktar ve durum (Kritik / Yeterli). Yalnızca kritikleri görmek için kaynağı süz.",
     [slot("kod", "Stok kodu alanı", None, ["sku", "stockcode", "stokkodu", "productcode", "code", "kod", "barcode", "barkod"]),
      slot("ad", "Ürün adı alanı", "String", ["productname", "product", "urun", "stockname", "name", "ad"]),
      slot("miktar", "Eldeki miktar alanı", "Number", ["unitsinstock", "stock", "stok", "onhand", "quantity", "miktar", "bakiye"]),
      slot("asgari", "Asgari stok alanı", "Number", ["reorderlevel", "minimumstock", "minstock", "asgari", "minimum", "kritik", "safetystock"])],
     {"page": A4,
      "reportHeader": title_band(PRINTED),
      "pageHeader": band(8, header_cells([("kod", 0, 30, "Left"), ("ad", 30, 66, "Left"), ("miktar", 96, 24, "Right"), ("asgari", 120, 24, "Right")], y=1)
                    + [text(144, 1, 18, 6, "Eksik", bold=True, background=BLUE, color="#FFFFFF", align="Right"),
                       text(162, 1, 18, 6, "Durum", bold=True, background=BLUE, color="#FFFFFF", align="Center")]),
      "styles": ZEBRA,
      "detail": band(6, [text(0, 0, 30, 6, "{[$kod]}"), text(30, 0, 66, 6, "{[$ad]}"),
                         text(96, 0, 24, 6, "{[$miktar]}", align="Right", format="N2"), text(120, 0, 24, 6, "{[$asgari]}", align="Right", format="N2"),
                         text(144, 0, 18, 6, "{Iif([$miktar] < [$asgari], [$asgari] - [$miktar], 0)}", align="Right", format="N2", bold=True),
                         text(162, 0, 18, 6, "{Iif([$miktar] < [$asgari], 'Kritik', 'Yeterli')}", align="Center", fontSize=8)],
                 evenStyle="zebra"),
      "reportFooter": band(9, [line(0, 1, 180, BLUE, 0.6),
                               text(0, 3, 180, 6, "{Count()} kalem, {Sum(Iif([$miktar] < [$asgari], 1, 0))} tanesi asgari düzeyin altında", bold=True)]),
      "pageFooter": page_footer()})

# ------------------------------------------------------------------ Sayım listesi
save("SayimListesi", "Sayım listesi", "Stok",
     "Depo sayımı için yazdırılan form: raf, kod, ürün ve kayıtlı miktar; sayılan miktar ve fark elle doldurulur, altta imza alanı.",
     [slot("raf", "Raf / depo alanı", "String", ["shelf", "raf", "location", "konum", "bin", "warehouse", "depo", "category", "kategori"]),
      slot("kod", "Stok kodu alanı", None, ["sku", "stockcode", "stokkodu", "productcode", "code", "kod", "barcode", "barkod"]),
      slot("ad", "Ürün adı alanı", "String", ["productname", "product", "urun", "stockname", "name", "ad"]),
      slot("miktar", "Kayıtlı miktar alanı", "Number", ["unitsinstock", "stock", "stok", "onhand", "quantity", "miktar", "bakiye"])],
     {"page": A4,
      "reportHeader": title_band("Sayım tarihi: ____ / ____ / ________      Sayan: ______________________"),
      "pageHeader": band(8, header_cells([("kod", 0, 30, "Left"), ("ad", 30, 72, "Left"), ("miktar", 102, 26, "Right")], y=1)
                    + [text(128, 1, 26, 6, "Sayılan", bold=True, background=BLUE, color="#FFFFFF", align="Center"),
                       text(154, 1, 26, 6, "Fark", bold=True, background=BLUE, color="#FFFFFF", align="Center")]),
      "groups": [{"expression": "[$raf]",
                  "header": band(8, [text(0, 1, 180, 6, "[$raf.caption]: {[$raf]}", bold=True, color=BLUE, background="#E8EFF8")])}],
      "detail": band(8, [text(0, 1, 30, 6, "{[$kod]}"), text(30, 1, 72, 6, "{[$ad]}"),
                         text(102, 1, 26, 6, "{[$miktar]}", align="Right", format="N2"),
                         rect(130, 0.8, 22, 6.4, fill="#FFFFFF"), rect(156, 0.8, 22, 6.4, fill="#FFFFFF"),
                         line(0, 7.9, 180)]),
      "reportFooter": band(28, [text(0, 6, 180, 6, "Toplam {Count()} kalem sayıldı.", color=GRAY),
                                line(0, 22, 60, "#111827", 0.4), text(0, 23, 60, 5, "Sayan", fontSize=8, color=GRAY, align="Center"),
                                line(120, 22, 60, "#111827", 0.4), text(120, 23, 60, 5, "Onaylayan", fontSize=8, color=GRAY, align="Center")]),
      "pageFooter": page_footer()})

# ================================================================== MALİ / SATIŞ
# ------------------------------------------------------------------ Alacak yaşlandırma
GUN = "DateDiffDay([$vade], Today())"
BUCKETS = [("0-30 gün", f"Iif({GUN} <= 30, [$tutar], 0)"),
           ("31-60 gün", f"Iif({GUN} > 30 And {GUN} <= 60, [$tutar], 0)"),
           ("61-90 gün", f"Iif({GUN} > 60 And {GUN} <= 90, [$tutar], 0)"),
           ("90+ gün", f"Iif({GUN} > 90, [$tutar], 0)")]


def buckets(y, wrap, **o):
    return [text(68 + k * 28, y, 28, 6, "{" + wrap.format(e) + "}", align="Right", format="N2", **o) for k, (_, e) in enumerate(BUCKETS)]


save("Yaslandirma", "Alacak yaşlandırma", "Mali",
     "Açık belgeleri vadeye göre 0-30, 31-60, 61-90 ve 90+ gün dilimlerine dağıtır; cari başına ve genel toplamla (alacak ya da borç yaşlandırma).",
     [slot("cari", "Cari / müşteri alanı", "String", ["customername", "customer", "musteri", "cari", "supplier", "tedarikci", "company", "firma", "account", "hesap"]),
      slot("belgeNo", "Belge numarası alanı", None, ["invoiceno", "faturano", "belgeno", "documentno", "orderid", "number", "no"]),
      slot("vade", "Vade tarihi alanı", "Date", ["duedate", "vade", "vadetarihi", "requireddate", "date", "tarih"]),
      slot("tutar", "Açık tutar alanı", "Number", ["openamount", "remaining", "kalan", "balance", "bakiye", "amount", "tutar", "total"])],
     {"page": A4,
      "reportHeader": title_band("Yaşlandırma tarihi: {Today():d}  |  Gün sayısı vade tarihinden bugüne hesaplanır."),
      "pageHeader": band(8, header_cells([("belgeNo", 0, 30, "Left"), ("vade", 30, 22, "Left")], y=1)
                    + [text(52, 1, 16, 6, "Gün", bold=True, background=BLUE, color="#FFFFFF", align="Right")]
                    + [text(68 + k * 28, 1, 28, 6, c, bold=True, background=BLUE, color="#FFFFFF", align="Right") for k, (c, _) in enumerate(BUCKETS)]),
      "groups": [{"expression": "[$cari]",
                  "header": band(9, [text(0, 1.5, 180, 7, "{[$cari]}", bold=True, fontSize=11, color=BLUE, background="#E8EFF8")]),
                  "footer": band(10, [line(0, 0.5, 180, BLUE, 0.4),
                                      text(0, 2, 68, 6, "Toplam: {Sum([$tutar]):N2}", bold=True)]
                                 + buckets(2, "Sum({})", bold=True))}],
      "styles": ZEBRA,
      "detail": band(6, [text(0, 0, 30, 6, "{[$belgeNo]}"), text(30, 0, 22, 6, "{[$vade]}", format="d"),
                         text(52, 0, 16, 6, "{" + GUN + "}", align="Right", format="N0")]
                        + buckets(0, "{}"),
                 evenStyle="zebra"),
      "reportFooter": band(11, [line(0, 1, 180, BLUE, 0.8),
                                text(0, 3, 68, 6, "Genel toplam: {Sum([$tutar]):N2}", bold=True, fontSize=10)]
                           + buckets(3, "Sum({})", bold=True)),
      "pageFooter": page_footer()})

# ------------------------------------------------------------------ Satış analizi (pay yüzdeli)
save("SatisAnalizi", "Satış analizi", "Satış",
     "Grup (kategori, müşteri, dönem) içinde ürün satışları: miktar, tutar ve grubun / genel toplamın içindeki pay yüzdesi.",
     [slot("grup", "Grup alanı", "String", ["categoryname", "category", "kategori", "customername", "customer", "musteri", "period", "donem", "region", "bolge", "group", "grup"]),
      slot("urun", "Ürün / kalem alanı", "String", ["productname", "product", "urun", "description", "aciklama", "name", "ad"]),
      slot("miktar", "Miktar alanı", "Number", ["quantity", "miktar", "adet", "qty"]),
      slot("tutar", "Tutar alanı", "Number", ["linetotal", "amount", "tutar", "total", "revenue", "ciro"])],
     {"page": A4,
      "reportHeader": title_band(PRINTED),
      "pageHeader": band(8, header_cells([("urun", 0, 78, "Left"), ("miktar", 78, 26, "Right"), ("tutar", 104, 34, "Right")], y=1)
                    + [text(138, 1, 21, 6, "Grup %", bold=True, background=BLUE, color="#FFFFFF", align="Right"),
                       text(159, 1, 21, 6, "Genel %", bold=True, background=BLUE, color="#FFFFFF", align="Right")]),
      "groups": [{"expression": "[$grup]",
                  "header": band(9, [text(0, 1.5, 180, 7, "{[$grup]}", bold=True, fontSize=11, color=BLUE, background="#E8EFF8")]),
                  "footer": band(9, [text(0, 1, 78, 6, "{[$grup]} toplamı", italic=True),
                                     text(78, 1, 26, 6, "{Sum([$miktar])}", italic=True, align="Right", format="N0"),
                                     text(104, 1, 34, 6, "{Sum([$tutar])}", bold=True, align="Right", format="N2")])}],
      "styles": ZEBRA,
      "detail": band(6, [text(0, 0, 78, 6, "{[$urun]}"),
                         text(78, 0, 26, 6, "{[$miktar]}", align="Right", format="N0"), text(104, 0, 34, 6, "{[$tutar]}", align="Right", format="N2"),
                         text(138, 0, 21, 6, "{PercentOfTotal([$tutar]):P1}", align="Right", color=GRAY),
                         text(159, 0, 21, 6, "{PercentOfTotal([$tutar], 'Report'):P1}", align="Right", color=GRAY)],
                 evenStyle="zebra"),
      "reportFooter": band(10, [line(0, 1, 180, BLUE, 0.6), text(0, 3, 78, 6, "Genel toplam", bold=True),
                                text(78, 3, 26, 6, "{Sum([$miktar])}", bold=True, align="Right", format="N0"),
                                text(104, 3, 34, 6, "{Sum([$tutar])}", bold=True, align="Right", format="N2")]),
      "pageFooter": page_footer()})

# ================================================================== E-POSTA: çok satırlı iletiler
def email_list(name, title, desc, slots, document):
    document["page"] = dict(EM_PAGE, height=297)
    save(name, title, "E-posta", desc, slots, document)


def em_head(cells):
    return [text(x, 0, w, 6, c, bold=True, background=LIGHT, color=GRAY, fontSize=8, align=a) for c, x, w, a in cells]


email_list("EpostaSiparisOnayi", "E-posta: sipariş onayı", "Sipariş başına ayrı ileti: selam, sipariş numarası ve tarihi, kalemler ve sipariş toplamı.",
           [slot("musteri", "Müşteri alanı", "String", ["customername", "customer", "musteri", "contactname", "name", "ad"]),
            slot("siparisNo", "Sipariş numarası alanı", None, ["orderno", "ordernumber", "siparisno", "orderid", "number", "no", "id"]),
            slot("tarih", "Sipariş tarihi alanı", "Date", ["orderdate", "siparistarihi", "date", "tarih"]),
            slot("urun", "Ürün alanı", "String", ["productname", "product", "urun", "description", "aciklama"]),
            slot("miktar", "Miktar alanı", "Number", ["quantity", "miktar", "adet", "qty"]),
            slot("tutar", "Kalem tutarı alanı", "Number", ["linetotal", "tutar", "amount", "total"])],
           {"groups": [{"expression": "[$siparisNo]", "pageBreakBefore": True,
                        "header": band(52, [rect(0, 0, W, 4, fill=BLUE, border=BLUE),
                                            text(0, 12, W, 10, "Siparişiniz alındı", fontSize=18, bold=True, color=BLUE),
                                            text(0, 26, W, 6, "Merhaba {[$musteri]},"),
                                            text(0, 33, W, 6, "{[$siparisNo]} numaralı siparişiniz {[$tarih]:d} tarihinde alındı. Özeti aşağıda.", color=GRAY)]
                                       + [dict(c, y=45) for c in em_head([("Ürün", 0, 86, "Left"), ("Miktar", 86, 22, "Right"), ("Tutar", 108, 32, "Right")])]),
                        "footer": band(34, [line(0, 1, W, BLUE, 0.6),
                                            text(60, 3, 48, 7, "Toplam", bold=True, fontSize=11, align="Right"),
                                            text(108, 3, 32, 7, "{Sum([$tutar])}", bold=True, fontSize=11, align="Right", format="N2"),
                                            line(0, 22, W), text(0, 25, W, 5, "Sorularınız için bu iletiyi yanıtlayabilirsiniz.", fontSize=8, color=GRAY)])}],
            "detail": band(7, [text(0, 0.5, 86, 6, "{[$urun]}"), text(86, 0.5, 22, 6, "{[$miktar]}", align="Right", format="N0"),
                               text(108, 0.5, 32, 6, "{[$tutar]}", align="Right", format="N2"), line(0, 6.9, W)])})

email_list("EpostaStokUyarisi", "E-posta: stok uyarısı", "Tek iletide kritik stok listesi: ürün, eldeki miktar, asgari düzey ve eksik. Kaynağı asgari altındakilerle süz.",
           [slot("ad", "Ürün adı alanı", "String", ["productname", "product", "urun", "stockname", "name", "ad"]),
            slot("miktar", "Eldeki miktar alanı", "Number", ["unitsinstock", "stock", "stok", "onhand", "quantity", "miktar", "bakiye"]),
            slot("asgari", "Asgari stok alanı", "Number", ["reorderlevel", "minimumstock", "minstock", "asgari", "minimum", "kritik", "safetystock"])],
           {"reportHeader": band(46, [rect(0, 0, W, 4, fill=RED, border=RED),
                                      text(0, 12, W, 10, "Stok uyarısı", fontSize=18, bold=True, color=RED),
                                      text(0, 26, W, 10, "{Today():d} itibarıyla {Count()} ürün asgari stok düzeyinde ya da altında. Sipariş vermeyi unutma.", color=GRAY)]
                                 + [dict(c, y=39) for c in em_head([("Ürün", 0, 74, "Left"), ("Eldeki", 74, 22, "Right"), ("Asgari", 96, 22, "Right"), ("Eksik", 118, 22, "Right")])]),
            "detail": band(7, [text(0, 0.5, 74, 6, "{[$ad]}"), text(74, 0.5, 22, 6, "{[$miktar]}", align="Right", format="N0"),
                               text(96, 0.5, 22, 6, "{[$asgari]}", align="Right", format="N0"),
                               text(118, 0.5, 22, 6, "{Iif([$miktar] < [$asgari], [$asgari] - [$miktar], 0)}", align="Right", format="N0", bold=True, color=RED),
                               line(0, 6.9, W)]),
            "reportFooter": band(14, [text(0, 6, W, 5, "Bu ileti otomatik gönderilmiştir.", fontSize=8, color=GRAY)])})

email("EpostaOdemeHatirlatma", "E-posta: ödeme hatırlatma", "Vadesi geçen belge için hatırlatma: belge numarası, tutar, vade, geciken gün ve ödeme bağlantısı.",
      [slot("musteri", "Müşteri alanı", "String", ["customername", "customer", "musteri", "company", "firma", "name"]),
       slot("belgeNo", "Belge numarası alanı", None, ["invoiceno", "faturano", "belgeno", "orderid", "fatura", "number", "id"]),
       slot("tutar", "Açık tutar alanı", "Number", ["openamount", "remaining", "kalan", "amount", "tutar", "total"]),
       slot("vade", "Vade tarihi alanı", "Date", ["duedate", "vade", "requireddate", "date", "tarih"]),
       slot("baglanti", "Ödeme bağlantısı alanı", "String", ["paymenturl", "url", "link", "baglanti", "href"])],
      [rect(0, 0, W, 4, fill=BLUE, border=BLUE),
       text(0, 12, W, 10, "Ödeme hatırlatması", fontSize=18, bold=True, color=BLUE),
       text(0, 28, W, 6, "Sayın {[$musteri]},"),
       text(0, 35, W, 10, "Aşağıdaki belgenin ödemesi kayıtlarımıza henüz ulaşmadı. Ödeme yaptıysanız bu iletiyi dikkate almayın.", color=GRAY),
       rect(0, 48, W, 38, fill=LIGHT),
       text(5, 51, 60, 6, "[$belgeNo.caption]", color=GRAY), text(70, 51, 65, 6, "{[$belgeNo]}", bold=True, align="Right"),
       text(5, 59, 60, 6, "[$tutar.caption]", color=GRAY), text(70, 59, 65, 6, "{[$tutar]}", bold=True, align="Right", format="N2"),
       text(5, 67, 60, 6, "[$vade.caption]", color=GRAY), text(70, 67, 65, 6, "{[$vade]}", bold=True, align="Right", format="d"),
       text(5, 75, 60, 6, "Geciken gün", color=GRAY), text(70, 75, 65, 6, "{DateDiffDay([$vade], Today())}", bold=True, align="Right", format="N0", color=RED)]
      + button(94, "Şimdi öde", "{[$baglanti]}")
      + [line(0, 116, W), text(0, 119, W, 5, "Sorularınız için bu iletiyi yanıtlayabilirsiniz.", fontSize=8, color=GRAY)], 130)

# ================================================================== TASARIMCI GALERİSİ
# Web tasarımcının sihirbazı (clients/reporting-designer, Rider eklentisi) şablonları tek betikten okur: window.CanFxTemplates.
GALLERY = OUT.parents[2] / "clients/reporting-designer/templates.js"
gallery = []
for path in sorted(OUT.glob("*.cfxtemplate")):
    template = json.loads(path.read_text(encoding="utf-8"))
    template.setdefault("name", path.stem)
    gallery.append(template)
GALLERY.write_text("// templates.js: hazır rapor şablonları (src/CanFx.Reporting.Documents/Templates). Üretilir: python3 tools/gen_templates.py\n"
                   "window.CanFxTemplates = " + json.dumps(gallery, ensure_ascii=False, separators=(",", ":")) + ";\n", encoding="utf-8")

print("ok:", len(list(OUT.glob("*.cfxtemplate"))), "şablon")
