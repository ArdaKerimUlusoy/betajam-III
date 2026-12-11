# Kartopu — Telefon Kumandası Sunucusu

Telefon → (HTTPS web sayfası) → bu sunucu → oyun.

## Çalıştırma (Windows)
1. Node.js LTS kurulu olmalı (https://nodejs.org).
2. `baslat.bat` dosyasına çift tıkla. İlk seferde paketleri ve cloudflared'ı indirir.
3. Terminalde bir `https://....trycloudflare.com` adresi ve QR kod çıkar.
4. Oyunu aç (Play). Sol altta 4 haneli kumanda kodu görünür.
5. Telefonla QR'ı okut → kodu gir → BAĞLAN → telefonu yan çevir.

## Başka PC'lerdeki oyuncular
Terminaldeki `wss://....trycloudflare.com/ws` adresini oyunun sol altındaki kutuya yapıştırıp Bağlan'a bassınlar.
Tünel adresi sunucu her açıldığında değişir. Kalıcı adres için bu klasör Render / Railway gibi
bir yere yüklenebilir (`npm start`, PORT ortam değişkeni otomatik okunur, tünel açılmaz).
