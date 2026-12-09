# Sidebar

Uygulama kabuğu: solda 220px koyu yan menü (Karne, Teklif Hattı, İş ve Gelir Planı, Giderler, Hedefler, Ayarlar), aktif öğe `aria-current="page"` ile `brand` zeminli; üstte sayfa adı ve kullanıcı (ad + rol + baş harfler). `sk-shell` iki sütunlu ızgaradır; tüketici içerik alanını sağ sütuna koyar. 560px altında (mobil karne) yan menü içeriğin üstünde yatay kayan bir şerite döner; şerit yalnız içeriği kadar yüksektir (`grid-template-rows: auto 1fr`), sayfa kısa olsa da uzamaz, artan yükseklik içerik alanına kalır; kahraman kartlar 2×2 dizilir.
