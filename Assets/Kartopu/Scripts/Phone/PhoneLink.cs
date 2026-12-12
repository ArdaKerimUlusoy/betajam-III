using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Net.WebSockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using Debug = UnityEngine.Debug;

/// <summary>
/// Telefon kumandası bağlantısı (GDD: telefon → web sayfası → WebSocket relay → oyun).
/// Oyun relay sunucusuna bağlanır, 4 haneli bir kod alır; telefon bu kodu girince
/// eğim (direksiyon/gaz) ve buton verileri buraya akar. Telefon yoksa klavye çalışmaya devam eder.
/// Sahneye eklemeye gerek yok: oyun açılınca kendiliğinden oluşur.
/// Sunucu bu bilgisayarda çalışmıyorsa projedeki KumandaSunucu klasöründen arka planda (pencere açmadan) başlatır.
/// </summary>
public class PhoneLink : MonoBehaviour
{
    public static PhoneLink Instance { get; private set; }

    const string PrefKey = "Kartopu.PhoneServer";
    const string DefaultServer = "ws://localhost:8080/ws";

    [Tooltip("Relay sunucusunun adresi. Sunucuyu çalıştıran PC: ws://localhost:8080/ws, diğerleri: wss://....trycloudflare.com/ws")]
    public string serverUrl = DefaultServer;
    [Tooltip("Bu süre boyunca veri gelmezse telefon kopmuş sayılır, klavyeye dönülür.")]
    public float timeout = 0.6f;
    public bool showPanel = true;

    // ---- Dışarıya açık ----
    public bool ServerConnected { get; private set; }
    public bool PhoneConnected { get; private set; }
    public string Code { get; private set; } = "";
    /// <summary>Relay sunucusunun herkese açık https adresi (tünel).</summary>
    public string PublicUrl { get; private set; } = "";
    /// <summary>Bu oyunun telefon adresi (kod içinde).</summary>
    public string PhonePageUrl { get; private set; } = "";
    public Texture2D QrTexture { get; private set; }
    /// <summary>Sunucu/tünel durumu (arayüzde gösterilir).</summary>
    public string StatusLine => serverLine.Length > 0 ? serverLine : status;
    public float Steer { get; private set; }
    public float Throttle { get; private set; }
    /// <summary>Telefon şu an kullanılabilir mi (bağlı ve veri taze)?</summary>
    public bool IsActive => PhoneConnected && Time.realtimeSinceStartup - lastInputTime < timeout;
    /// <summary>Bu karede "Kar At" butonuna basıldı mı?</summary>
    public bool FirePressed { get; private set; }
    /// <summary>Bu karede "Buff" butonuna basıldı mı?</summary>
    public bool BuffPressed { get; private set; }
    /// <summary>Bu karede telefon kaç kez sallandı (yutulunca kurtulmak için).</summary>
    public int Shakes { get; private set; }

    // ---------------- Oyun → telefon ----------------

    float lastBuzz = -10f;

    /// <summary>Telefonu titret (ms: titreşim, bekleme, titreşim...). iPhone titreşmez, ekran parlar.</summary>
    public void Buzz(params int[] pattern)
    {
        if (!PhoneConnected || ServerVersion < 7 || pattern == null || pattern.Length == 0) return;
        if (Time.realtimeSinceStartup - lastBuzz < 0.07f) return;
        lastBuzz = Time.realtimeSinceStartup;
        Send("{\"type\":\"buzz\",\"p\":[" + string.Join(",", pattern) + "]}");
    }

    string lastHint = "";

    /// <summary>Telefon ekranında büyük yazı (boş yazı = kaldır).</summary>
    public void Hint(string text, Color color, int ms = 0)
    {
        if (!PhoneConnected || ServerVersion < 7) return;
        text = text ?? "";
        if (text == lastHint && ms == 0) return;
        lastHint = text;
        Send("{\"type\":\"hint\",\"text\":\"" + text.Replace("\\", "").Replace("\"", "") + "\",\"ms\":" + ms +
             ",\"color\":\"#" + ColorUtility.ToHtmlStringRGB(color) + "\"}");
    }

    /// <summary>Bağlı relay sunucusunun sürümü (3+: diğer oyuncuların telefonlarını izleyebilir).</summary>
    public int ServerVersion { get; private set; }
    public bool SupportsWatch => ServerConnected && ServerVersion >= 3;

    // ---- Başka oyuncuların telefonları (host doğrudan izler: düşük gecikme) ----
    public class RemotePhone
    {
        public float steer, throttle, lastTime = -100f;
        public bool connected;
        public int fireCount, buffCount, pendingFire, pendingBuff, shakeCount, pendingShake;
        public bool haveCounts;
        public bool IsActive(float timeout) => connected && Time.realtimeSinceStartup - lastTime < timeout;
    }

    readonly Dictionary<string, RemotePhone> remotes = new Dictionary<string, RemotePhone>();
    readonly HashSet<string> watching = new HashSet<string>();

    /// <summary>Bu kodun telefonunu izle (host: diğer oyuncunun telefonu doğrudan buraya da gelsin).</summary>
    public void Watch(string code)
    {
        if (string.IsNullOrEmpty(code) || code == Code || watching.Contains(code)) return;
        watching.Add(code);
        if (SupportsWatch) Send("{\"type\":\"watch\",\"code\":\"" + code + "\"}");
    }

    public void Unwatch(string code)
    {
        if (string.IsNullOrEmpty(code) || !watching.Remove(code)) return;
        remotes.Remove(code);
        if (SupportsWatch) Send("{\"type\":\"unwatch\",\"code\":\"" + code + "\"}");
    }

    /// <summary>İzlenen telefonun durumu (veri yoksa null).</summary>
    public RemotePhone Remote(string code)
    {
        RemotePhone r;
        return !string.IsNullOrEmpty(code) && remotes.TryGetValue(code, out r) ? r : null;
    }

    bool sending;
    readonly Queue<string> outbox = new Queue<string>();

    async void Send(string text)
    {
        outbox.Enqueue(text);
        if (sending) return;
        sending = true;
        try
        {
            while (outbox.Count > 0)
            {
                var ws = socket;
                string msg = outbox.Dequeue();
                if (ws == null || ws.State != WebSocketState.Open) { outbox.Clear(); break; }
                var bytes = Encoding.UTF8.GetBytes(msg);
                await ws.SendAsync(new ArraySegment<byte>(bytes), WebSocketMessageType.Text, true, CancellationToken.None);
            }
        }
        catch { outbox.Clear(); }
        finally { sending = false; }
    }

    // Arka planda başlatılan sunucu (editörde play'ler arası açık kalır, boşta kalırsa kendini kapatır).
    static Process serverProcess;
    static string serverLine = "";
    bool launchTried;
    bool oldServer;

    bool IsLocalServer => serverUrl.Contains("localhost") || serverUrl.Contains("127.0.0.1");

    ClientWebSocket socket;
    CancellationTokenSource cts;
    float lastInputTime = -100f;
    int fireCount, buffCount, pendingFire, pendingBuff, shakeCount, pendingShake;
    bool haveCounts;
    string status = "";
    string editUrl;
    GUIStyle textStyle, codeStyle;

    [Serializable]
    class Msg
    {
        public string type;
        public string code;
        public string url;
        public string phoneUrl;
        public string[] qr;
        public bool connected;
        public int version;
        public float s, t;
        public int f, b, k;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        if (Instance) return;
        var go = new GameObject("TelefonKumanda");
        DontDestroyOnLoad(go);
        go.AddComponent<PhoneLink>();
    }

    void Awake()
    {
        if (Instance && Instance != this) { Destroy(gameObject); return; }
        Instance = this;
        serverUrl = PlayerPrefs.GetString(PrefKey, serverUrl);
        editUrl = serverUrl;
        logPath = Path.Combine(ServerDir, "sunucu.log");
    }

    void Start() => Reconnect();

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
        Close();
    }

    // Sunucudan gelen mesajlar arka planda okunur, burada (ana iş parçacığında) hepsi birden işlenir.
    // Eskiden her mesaj bir kare bekliyordu: 4 telefon x 30 mesaj/sn > kare hızı olunca kuyruk birikiyor,
    // telefonla oynayanlar giderek artan gecikme (lag) yaşıyordu.
    readonly ConcurrentQueue<string> inbox = new ConcurrentQueue<string>();

    /// <summary>Bekleyen tüm mesajları hemen işle (FixedUpdate'ten de çağrılabilir; en taze girdi için).</summary>
    public void Pump()
    {
        while (inbox.TryDequeue(out var json)) Handle(json);
    }

    void Update()
    {
        Pump();
        // Buton basışlarını tek karelik olaylara çevir.
        if (!PhoneConnected && QrTexture == null) TailServerLog();

        FirePressed = pendingFire > 0;
        BuffPressed = pendingBuff > 0;
        Shakes = pendingShake;
        pendingFire = pendingBuff = pendingShake = 0;
    }

    // ---------------- Bağlantı ----------------

    /// <summary>Başka bir relay sunucusuna geç (online'da host'un adresi buraya gelir).</summary>
    public void UseServer(string url)
    {
        if (string.IsNullOrEmpty(url) || url == serverUrl) return;
        serverUrl = url;
        editUrl = url;
        serverLine = "";
        logPath = null; // artık yerel sunucunun günlüğü önemli değil
        Reconnect();
    }

    public void Reconnect()
    {
        Close();
        cts = new CancellationTokenSource();
        RunLoop(cts.Token);
    }

    void Close()
    {
        cts?.Cancel();
        cts = null;
        try { socket?.Abort(); } catch { }
        socket?.Dispose();
        socket = null;
        ServerConnected = PhoneConnected = false;
        Code = "";
        BuildQr(null);
    }

    // Unity'de async devamları ana iş parçacığında çalışır; kilit gerekmez.
    async void RunLoop(CancellationToken token)
    {
        while (!token.IsCancellationRequested)
        {
            try
            {
                socket = new ClientWebSocket();
                status = "Sunucuya bağlanılıyor...";
                await socket.ConnectAsync(new Uri(serverUrl + (serverUrl.Contains("?") ? "&" : "?") + "role=game"), token);
                ServerConnected = true;
                status = "";
                await ReceiveLoop(socket, token);
            }
            catch (Exception e) when (!(e is OperationCanceledException))
            {
                status = "Kumanda sunucusuna bağlanılamadı (" + e.Message + ")";
                if (IsLocalServer) TryLaunchLocalServer();
            }
            catch (OperationCanceledException) { return; }

            ServerConnected = PhoneConnected = false;
            Code = "";
            if (token.IsCancellationRequested) return;
            try { await Task.Delay(launchTried ? 1500 : 3000, token); } catch { return; }
        }
    }

    async Task ReceiveLoop(ClientWebSocket ws, CancellationToken token)
    {
        var buffer = new byte[4096];
        var sb = new StringBuilder();
        while (ws.State == WebSocketState.Open && !token.IsCancellationRequested)
        {
            sb.Clear();
            WebSocketReceiveResult result;
            do
            {
                // ConfigureAwait(false): okuma ana iş parçacığını (kareyi) beklemez.
                result = await ws.ReceiveAsync(new ArraySegment<byte>(buffer), token).ConfigureAwait(false);
                if (result.MessageType == WebSocketMessageType.Close)
                {
                    status = "Sunucu bağlantıyı kapattı.";
                    return;
                }
                sb.Append(Encoding.UTF8.GetString(buffer, 0, result.Count));
            } while (!result.EndOfMessage);

            inbox.Enqueue(sb.ToString());
        }
    }

    void Handle(string json)
    {
        Msg m;
        try { m = JsonUtility.FromJson<Msg>(json); }
        catch { return; }
        if (m == null) return;

        // Kod etiketli mesaj = izlediğimiz başka bir oyuncunun telefonu.
        if (!string.IsNullOrEmpty(m.code) && m.type != "code")
        {
            HandleRemote(m);
            return;
        }

        switch (m.type)
        {
            case "code":
                oldServer = m.version < 2;
                ServerVersion = m.version;
                remotes.Clear();
                if (ServerVersion < RequiredServerVersion && IsLocalServer) RestartOldLocalServer();
                if (ServerVersion >= 3)
                    foreach (var w in watching) Send("{\"type\":\"watch\",\"code\":\"" + w + "\"}");
                Code = m.code;
                PublicUrl = m.url ?? "";
                PhonePageUrl = m.phoneUrl ?? "";
                BuildQr(m.qr);
                break;
            case "phone":
                PhoneConnected = m.connected;
                if (!m.connected) { Steer = Throttle = 0f; haveCounts = false; }
                break;
            case "input":
                PhoneConnected = true;
                Steer = Mathf.Clamp(m.s, -1f, 1f);
                Throttle = Mathf.Clamp(m.t, -1f, 1f);
                lastInputTime = Time.realtimeSinceStartup;
                if (haveCounts)
                {
                    if (m.f != fireCount) pendingFire++;
                    if (m.b != buffCount) pendingBuff++;
                    pendingShake += Mathf.Clamp(m.k - shakeCount, 0, 3);
                }
                fireCount = m.f;
                buffCount = m.b;
                shakeCount = m.k;
                haveCounts = true;
                break;
        }
    }

    void HandleRemote(Msg m)
    {
        if (!watching.Contains(m.code)) return;
        RemotePhone r;
        if (!remotes.TryGetValue(m.code, out r)) remotes[m.code] = r = new RemotePhone();
        if (m.type == "phone")
        {
            r.connected = m.connected;
            if (!m.connected) { r.steer = r.throttle = 0f; r.haveCounts = false; }
        }
        else if (m.type == "input")
        {
            r.connected = true;
            r.steer = Mathf.Clamp(m.s, -1f, 1f);
            r.throttle = Mathf.Clamp(m.t, -1f, 1f);
            r.lastTime = Time.realtimeSinceStartup;
            if (r.haveCounts)
            {
                if (m.f != r.fireCount) r.pendingFire++;
                if (m.b != r.buffCount) r.pendingBuff++;
                r.pendingShake += Mathf.Clamp(m.k - r.shakeCount, 0, 3);
            }
            r.fireCount = m.f;
            r.buffCount = m.b;
            r.shakeCount = m.k;
            r.haveCounts = true;
        }
    }

    static bool restartedOld;
    /// <summary>Bu kodun beklediği en düşük sunucu sürümü (KumandaSunucu/server.js VERSION).</summary>
    const int RequiredServerVersion = 7;

    /// <summary>
    /// Bu bilgisayarda eski sürüm kumanda sunucusu açık kalmış: kapatıp yenisini başlat
    /// (yeni sürüm diğer oyuncuların telefonlarını host'a doğrudan iletir, gecikme düşer).
    /// </summary>
    void RestartOldLocalServer()
    {
#if UNITY_EDITOR_WIN || UNITY_STANDALONE_WIN
        if (restartedOld) return;
        restartedOld = true;
        Debug.Log("[Kumanda] Eski sunucu sürümü (" + ServerVersion + ") kapatılıp yenisi başlatılıyor.");
        int port = 8080;
        try { port = new Uri(serverUrl).Port; } catch { }
        string kill = "for /f \"tokens=5\" %a in ('netstat -ano ^| findstr :" + port +
                      " ^| findstr LISTENING') do taskkill /PID %a /T /F";
        try
        {
            var p = Process.Start(new ProcessStartInfo("cmd.exe", "/c " + kill)
                { CreateNoWindow = true, UseShellExecute = false });
            p?.WaitForExit(3000);
        }
        catch (Exception e) { Debug.LogWarning("[Kumanda] Eski sunucu kapatılamadı: " + e.Message); return; }
        launchTried = false;
        serverProcess = null;
        Reconnect(); // bağlanamayınca yeni sunucuyu kendisi başlatır
#endif
    }

    // ---------------- Yerel sunucuyu otomatik başlat ----------------

    void TryLaunchLocalServer()
    {
#if UNITY_EDITOR_WIN || UNITY_STANDALONE_WIN
        if (launchTried) return;
        launchTried = true;
        if (serverProcess != null)
        {
            try { if (!serverProcess.HasExited) return; } catch { }
        }

        // Editörde: proje klasörü. Build'de: .exe'nin yanı (build sırasında oraya kopyalanır).
        string dir = ServerDir;
        string cmd = Path.Combine(dir, "calistir.cmd");
        if (!File.Exists(cmd))
        {
            status = "KumandaSunucu klasörü bulunamadı: " + dir;
            return;
        }

        // Çıktı sunucu.log dosyasına yazılır (pipe kullanmıyoruz: editör yeniden derlenince kopmasın).
        logPath = Path.Combine(dir, "sunucu.log");
        var psi = new ProcessStartInfo("cmd.exe", "/c \"\"" + cmd + "\" > \"" + logPath + "\" 2>&1\"")
        {
            WorkingDirectory = dir,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        try
        {
            serverProcess = Process.Start(psi);
            serverLine = "Kumanda sunucusu başlatılıyor (ilk sefer 1 dk sürebilir)...";
        }
        catch (Exception e)
        {
            status = "Sunucu başlatılamadı: " + e.Message;
        }
#endif
    }

    static string logPath;
    static string ServerDir => Path.GetFullPath(Path.Combine(Application.dataPath, "..", "KumandaSunucu"));
    float nextLogRead;

    /// <summary>Sunucu günlüğünün son satırını oku (panelde durum olarak gösterilir).</summary>
    void TailServerLog()
    {
        if (string.IsNullOrEmpty(logPath) || Time.unscaledTime < nextLogRead) return;
        nextLogRead = Time.unscaledTime + 1f;
        try
        {
            using (var fs = new FileStream(logPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                long start = Math.Max(0, fs.Length - 2048);
                fs.Seek(start, SeekOrigin.Begin);
                var bytes = new byte[fs.Length - start];
                int read = fs.Read(bytes, 0, bytes.Length);
                var lines = Encoding.UTF8.GetString(bytes, 0, read).Split('\n');
                for (int k = lines.Length - 1; k >= 0; k--)
                {
                    string l = lines[k].Trim();
                    if (l.Length == 0) continue;
                    if (l != serverLine) Debug.Log("[Kumanda] " + l);
                    serverLine = l;
                    break;
                }
            }
        }
        catch { /* dosya henüz yok */ }
    }

    void OnApplicationQuit()
    {
#if !UNITY_EDITOR && UNITY_STANDALONE_WIN
        // Oyundan çıkınca sunucuyu ve tüneli kapat (editörde açık bırakılır ki her Play'de yeni adres çıkmasın).
        try
        {
            if (serverProcess != null && !serverProcess.HasExited)
                Process.Start(new ProcessStartInfo("taskkill", "/PID " + serverProcess.Id + " /T /F")
                    { CreateNoWindow = true, UseShellExecute = false });
        }
        catch { }
#endif
    }

    void BuildQr(string[] rows)
    {
        if (QrTexture) Destroy(QrTexture);
        QrTexture = null;
        if (rows == null || rows.Length == 0) return;

        int n = rows.Length, quiet = 2, size = n + quiet * 2;
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
        { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
        var px = new Color32[size * size];
        for (int i = 0; i < px.Length; i++) px[i] = new Color32(255, 255, 255, 255);
        for (int r = 0; r < n; r++)
            for (int c = 0; c < n && c < rows[r].Length; c++)
                if (rows[r][c] == '1')
                    px[(size - 1 - (r + quiet)) * size + (c + quiet)] = new Color32(0, 0, 0, 255); // doku alttan başlar
        tex.SetPixels32(px);
        tex.Apply();
        QrTexture = tex;
    }

    // ---------------- Ekran ----------------

    void OnGUI()
    {
        if (!showPanel || GameUI.Active) return;
        if (textStyle == null)
        {
            textStyle = new GUIStyle(GUI.skin.label) { fontSize = 15, wordWrap = true };
            codeStyle = new GUIStyle(GUI.skin.label) { fontSize = 26, fontStyle = FontStyle.Bold };
        }

        bool showQr = !PhoneConnected && QrTexture != null;
        float w = showQr ? 250f : 380f;
        float h = PhoneConnected ? 64f : showQr ? 330f : 150f;
        var r = new Rect(16, Screen.height - h - 48, w, h);
        GUI.Box(r, GUIContent.none);
        GUILayout.BeginArea(new Rect(r.x + 10, r.y + 6, w - 20, h - 12));

        if (PhoneConnected)
        {
            GUILayout.Label(IsActive ? "Telefon bağlı" : "Telefon bağlı (veri yok, klavye aktif)", textStyle);
            GUILayout.Label($"Direksiyon {Steer:+0.00;-0.00}   Gaz {Throttle:+0.00;-0.00}", textStyle);
        }
        else if (showQr)
        {
            GUILayout.Label("Telefonla okut:", textStyle);
            Rect q = GUILayoutUtility.GetRect(220, 220, GUILayout.Width(220), GUILayout.Height(220));
            GUI.DrawTexture(q, QrTexture, ScaleMode.ScaleToFit);
            GUILayout.Label("Kod: " + Code, codeStyle);
        }
        else if (ServerConnected && Code.Length > 0)
        {
            GUILayout.Label("Telefon kumandası kodu:", textStyle);
            GUILayout.Label(Code, codeStyle);
            GUILayout.Label(oldServer
                ? "Eski sürüm sunucu açık: açık siyah pencereleri kapat (ya da Görev Yöneticisi'nden node.exe'yi sonlandır)."
                : "QR hazırlanıyor (tünel açılıyor)... " + serverLine, textStyle);
        }
        else
        {
            string info = serverLine.Length > 0 ? serverLine
                : status.Length > 0 ? status : "Kumanda sunucusu bekleniyor...";
            if (serverLine.Contains("Node.js kurulu degil"))
                info = "Bu bilgisayarda Node.js yok, sorun değil: bir odaya katılınca QR kod host'tan gelecek. " +
                       "(Oda kuracak kişinin Node.js kurması gerekir.)";
            GUILayout.Label(info, textStyle);
            GUILayout.BeginHorizontal();
            editUrl = GUILayout.TextField(editUrl, GUILayout.Width(260));
            if (GUILayout.Button("Bağlan"))
            {
                serverUrl = editUrl.Trim();
                PlayerPrefs.SetString(PrefKey, serverUrl);
                Reconnect();
            }
            GUILayout.EndHorizontal();
        }
        GUILayout.EndArea();
    }
}
