# CareerCoach — AI Kariyer Koçu & Mülakat Simülatörü

**ASP.NET Core Minimal API**, **Entity Framework Core (SQLite)** ve resmi **Google Gemini (`Google.GenAI`) .NET SDK** kullanılarak geliştirilmiş; çok ajanlı (multi-agent) ve multimodal yapay zekâ destekli kariyer analizi ve canlı mülakat simülatörü.

## Özellikler

- **Multimodal CV Analizi (`CvAnalyzerService`):** PDF, PNG, JPEG veya WEBP formatındaki CV dosyalarını ham byte (`InlineData` / `Blob`) olarak doğrudan Gemini'a gönderir ve hedef iş ilanıyla kıyaslar.
- **Structured Output (`ResponseSchema`):** Analiz sonucunu kesin JSON şemasıyla (`MatchScore`, `Summary`, `Strengths`, `MissingSkills`, `InterviewFocusTopics`) üretir.
- **Çok Ajanlı Akış (Multi-Agent Pipeline):** 1. Ajan'ın ürettiği analiz raporu ve eksik beceriler, 2. Ajan'a (`InterviewAgentService`) bağlam olarak aktarılır.
- **Function / Tool Calling (`save_interview_result`):** Mülakat tamamlandığında Gemini tanımlı C# aracını çağırarak adayın 0–100 arası mülakat puanını ve özet değerlendirmesini SQLite veritabanına kalıcı olarak kaydeder.
- **Oturum ve Sohbet Geçmişi (EF Core + SQLite):** Tüm analiz oturumları ve çok turlu mülakat mesajları `careercoach.db` içinde saklanır.
- **Sade Web Arayüzü (`wwwroot/index.html`):** CV yükleme, geçmiş oturumları görüntüleme, analiz raporu ve canlı mülakat sohbet ekranı.

## Kullanılan Teknolojiler

- **.NET 11** (ASP.NET Core Minimal API + Static Files)
- **Google.GenAI** (`2.5.0`) — `gemini-3.8-flash`
- **Entity Framework Core + SQLite** (`Microsoft.EntityFrameworkCore.Sqlite`)
- **Vanilla HTML / CSS / JavaScript** (`fetch` API)

## Proje Yapısı

```text
CareerCoach.Web/
├── AI/
│   ├── CvAnalyzerService.cs        # 1. Ajan: Multimodal CV + ilan analizi (ResponseSchema)
│   └── InterviewAgentService.cs    # 2. Ajan: Bağlamsal mülakatçı ve Tool Calling döngüsü
├── Data/
│   └── AppDbContext.cs             # EF Core SQLite DbContext
├── Models/
│   ├── AnalysisSession.cs          # Analiz oturumu veritabanı modeli
│   ├── CvAnalysisResult.cs         # Yapılandırılmış analiz JSON DTO'su
│   ├── InterviewDtos.cs            # Mülakat istek/yanıt DTO'ları
│   └── InterviewMessage.cs         # Sohbet mesajı veritabanı modeli
├── wwwroot/
│   └── index.html                  # Tek sayfa web arayüzü
└── Program.cs                      # DI kayıtları, veritabanı başlatma ve Minimal API uçları
```

## Kurulum ve Çalıştırma

1. Depoyu klonlayın ve proje klasörüne geçin:
   ```bash
   git clone https://github.com/beriltzcn/CareerCoach.git
   cd CareerCoach
   ```

2. Gemini API anahtarınızı **User Secrets** ile tanımlayın:
   ```bash
   dotnet user-secrets set "Gemini:ApiKey" "GEMINI_API_ANAHTARINIZ"
   ```

3. Uygulamayı başlatın:
   ```bash
   dotnet run
   ```

4. Terminalde görünen `http://localhost:XXXX` adresini tarayıcıda açın. *(İlk çalıştırmada `careercoach.db` otomatik oluşturulur.)*

## API Uçları

| Metot | Yol | Açıklama |
| --- | --- | --- |
| `GET` | `/api/test-ai` | Gemini API bağlantı testi |
| `POST` | `/api/analyze` | `multipart/form-data` ile CV dosyası + iş ilanı analizi |
| `GET` | `/api/sessions` | Geçmiş analiz oturumlarını listeler |
| `GET` | `/api/sessions/{id}` | Tek oturumun analiz raporunu ve mesaj geçmişini döner |
| `POST` | `/api/sessions/{id}/interview` | Mülakat simülatörüne mesaj gönderir ve gerekirse Tool Calling çalıştırır |
