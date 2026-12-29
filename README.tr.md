# Claude Limit Widget

[English](README.md)

Claude'un 5 saatlik ve haftalık limitini Windows taskbar'ında, saatin yanında, tüm monitörlerde gösterir.
Bilgisayarındaki Claude Code oturumunu kullanır, ayrıca giriş yapman gerekmez.

![Widget stilleri, limit paneli ve ayarlar](docs/preview.png)

- **Sol tık** detayları açar: sıfırlanma saatleri ve haftalık kullanımın ürünlere dağılımı.
- **Sağ tık** menüyü açar: Yenile, Ayarlar, Çıkış.
- Limite yaklaştıkça renk önce sarıya, sonra kırmızıya döner.
- Saatin yanında başka bir program varsa widget onun soluna geçer.

## Ayarlar

- **Tema:** Claude, Okyanus, Orman, Menekşe, Gül, Mono veya kendi rengin
- **Widget stili:** çubuk, halka veya sade
- **Panel:** otomatik, koyu veya açık
- **Yüzde:** kullanılan veya kalan
- **Yenileme:** 2, 5 veya 10 dakikada bir
- **Dil:** otomatik, Türkçe veya İngilizce
- **Aç/kapat:** logo, sıfırlanma süresi, tüm monitörler, Windows ile başlat

## Kurulum

1. **[ClaudeLimitWidget.exe dosyasını indir](https://github.com/yusufpeksen/claude-limit-widget/releases/latest/download/ClaudeLimitWidget.exe)** ve kalıcı bir klasöre koy.
2. Çalıştır. Kurulum yok.
3. Windows'la başlaması için widget'a sağ tıkla, Ayarlar'dan "Windows ile başlat"ı aç.

Exe imzalı değil, bu yüzden Windows uyarı gösterebilir. **Ek bilgi**, ardından **Yine de çalıştır** seç.

Windows 10 (1809 veya üstü) ya da Windows 11 (x64 veya ARM64) ve Claude aboneliğiyle giriş yapılmış [Claude Code](https://claude.com/claude-code) gerekir.
Daha eski Windows sürümleri desteklenmez, çünkü Claude Code onlarda çalışmaz.
Dikey taskbar'da widget kompakt halka görünümüne geçer.

Kaldırmak için Ayarlar'dan "Windows ile başlat"ı kapat, Çıkış'ı seç ve exe'yi sil.
Ayarlar ve son bilinen limitler `%LOCALAPPDATA%\ClaudeLimitWidget` klasöründedir.

## Gizlilik ve sınırlar

- Widget token'ı `%USERPROFILE%\.claude\.credentials.json` dosyasından (veya `CLAUDE_CONFIG_DIR`) okur.
  Dosyaya yazmaz, token'ı saklamaz ve yalnızca `api.anthropic.com` adresine gönderir.
- Süresi dolan token'ı yenilemez, çünkü bu Claude Code oturumunu kapatabilir. Claude Code'u yeniden kullanana kadar widget soluk görünür.
- Belgelenmemiş bir Anthropic adresine (`/api/oauth/usage`) dayanır. Windows'ta taskbar'a widget gömmenin resmi yolu da yoktur.
  İkisinden birine gelen güncelleme widget'ı bozabilir.
- Windows widget'a yer ayırmaz. Taskbar kalabalıklaşınca widget küçülür, ama tamamen dolu taskbar'da yine de bir düğmeyi kapatabilir.

## Geliştirme

`build.cmd` exe'yi Windows'la gelen C# derleyicisiyle üretir, SDK gerekmez. `build.cmd test` testleri çalıştırır. Yeniden derlemeden önce widget'tan çık, Windows çalışan exe'yi kilitler.

Bu resmi olmayan bir projedir, Anthropic ile bağlantısı yoktur.
