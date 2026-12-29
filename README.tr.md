# Claude Limit Widget

[English](README.md)

Claude'un 5 saatlik ve haftalık limitini Windows 11 taskbar'ında, saatin yanında, tüm monitörlerde gösterir.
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

Windows 11 ve Claude aboneliğiyle giriş yapılmış [Claude Code](https://claude.com/claude-code) gerekir.
SDK gerekmez, derleme Windows'la gelen C# derleyicisini kullanır.

1. Bu depoyu kalıcı bir klasöre indir veya klonla.
2. `build.cmd` dosyasını çalıştır.
3. `ClaudeLimitWidget.exe` dosyasını çalıştır.

Kaldırmak için Ayarlar'dan "Windows ile başlat"ı kapat, Çıkış'ı seç ve klasörü sil.
Ayarlar ve son bilinen limitler `%LOCALAPPDATA%\ClaudeLimitWidget` klasöründedir.

## Gizlilik ve sınırlar

- Widget token'ı `%USERPROFILE%\.claude\.credentials.json` dosyasından (veya `CLAUDE_CONFIG_DIR`) okur.
  Dosyaya yazmaz, token'ı saklamaz ve yalnızca `api.anthropic.com` adresine gönderir.
- Süresi dolan token'ı yenilemez, çünkü bu Claude Code oturumunu kapatabilir. Claude Code'u yeniden kullanana kadar widget soluk görünür.
- Belgelenmemiş bir Anthropic adresine (`/api/oauth/usage`) dayanır. Windows 11'de taskbar'a widget gömmenin resmi yolu da yoktur.
  İkisinden birine gelen güncelleme widget'ı bozabilir.
- Windows widget'a yer ayırmaz. Çok pencere açıkken taskbar düğmeleri altında kalabilir.

## Geliştirme

`build.cmd test` testleri çalıştırır. Yeniden derlemeden önce widget'tan çık, Windows çalışan exe'yi kilitler.

Bu resmi olmayan bir projedir, Anthropic ile bağlantısı yoktur.
