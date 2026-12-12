using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using Unity.Services.Authentication;
using Unity.Services.Core;
using Unity.Services.Multiplayer;
using UnityEngine;

/// <summary>
/// Bağlantı menüsü ve oda kuralları (en fazla 4 oyuncu).
/// Kodla (önerilen): "Oda Kur" Unity Relay üzerinden oda açar ve bir kod verir; diğerleri kodu yazıp katılır.
///   Port açmaya, aynı ağda olmaya gerek yok. Projenin Unity Cloud'a bağlı olması gerekir.
/// IP ile (yedek): aynı ağda ya da sanal LAN'da doğrudan bağlantı.
/// </summary>
[RequireComponent(typeof(NetworkManager), typeof(UnityTransport))]
public class NetworkLauncher : MonoBehaviour
{
    public string address = "127.0.0.1";
    public ushort port = 7777;

    NetworkManager nm;
    UnityTransport transport;
    string portText;
    string status = "";
    string[] localIps;
    string joinCodeInput = "";
    ISession session;
    bool busy;
    GUIStyle titleStyle, textStyle, buttonStyle, fieldStyle, codeStyle;

    // ---------------- Arayüz (GameUI) için ----------------
    public string Status => status;
    public bool Busy => busy;
    /// <summary>Kodla kurulan/katılınan odanın kodu (IP ile bağlantıda boş).</summary>
    public string SessionCode => session != null ? session.Code : "";
    public string LocalIp => localIps != null && localIps.Length > 0 ? localIps[0] : "";
    public string PortText { get => portText; set => portText = value; }

    public void JoinCodeSession(string code)
    {
        joinCodeInput = code ?? "";
        JoinCodeSession();
    }

    public void StartClient(string ip)
    {
        address = string.IsNullOrWhiteSpace(ip) ? address : ip.Trim();
        StartClient();
    }

    void Awake()
    {
        nm = GetComponent<NetworkManager>();
        transport = GetComponent<UnityTransport>();
        // Ağ güncelleme hızı = fizik hızı (FixedUpdate, varsayılan 50/sn). 60 iken fizik 50'de kaldığı için
        // her 5-6 güncellemeden biri boş gidiyor, diğer oyuncuların topları kesik kesik (titreyerek) görünüyordu.
        // Herkes aynı kodu çalıştırdığı için ayar her makinede aynı olur.
        if (nm && nm.NetworkConfig != null)
            nm.NetworkConfig.TickRate = (uint)Mathf.Clamp(Mathf.RoundToInt(1f / Time.fixedDeltaTime), 30, 60);
        // Asıl lag sebebi: Player.log'da "Receive queue is full, some packets could be dropped (128)".
        // Bir karede 128'den fazla paket gelince fazlası ATILIYORDU; kaybolan güvenilir paketler yeniden
        // gönderilene kadar istemcide her şey donuyor, sonra toplar ışınlanıyordu. Kuyruğu büyütüyoruz.
        if (transport) transport.MaxPacketQueueSize = 4096;
        portText = port.ToString();
        localIps = FindLocalIPv4();
    }

    void OnEnable()
    {
        nm.ConnectionApprovalCallback = Approve;
        nm.OnClientDisconnectCallback += OnClientDisconnect;
    }

    void OnDisable()
    {
        if (!nm) return;
        nm.ConnectionApprovalCallback = null;
        nm.OnClientDisconnectCallback -= OnClientDisconnect;
    }

    // ---------------- Bağlantı ----------------

    public void StartHost()
    {
        if (!ParsePort()) return;
        PlayerSlots.Clear();
        nm.NetworkConfig.ConnectionApproval = true;
        transport.SetConnectionData("127.0.0.1", port, "0.0.0.0"); // tüm ağ kartlarından dinle
        status = nm.StartHost() ? "" : "Host başlatılamadı (port kullanımda olabilir).";
    }

    public void StartClient()
    {
        if (!ParsePort()) return;
        transport.SetConnectionData(address.Trim(), port);
        status = nm.StartClient() ? "Bağlanılıyor..." : "İstemci başlatılamadı.";
    }

    // ---------------- Kodla bağlanma (Unity Relay / Sessions) ----------------

    async System.Threading.Tasks.Task EnsureSignedIn()
    {
        if (UnityServices.State != ServicesInitializationState.Initialized)
        {
            // Aynı bilgisayarda birden fazla kopya açılınca kimlikler çakışmasın diye rastgele profil.
            var options = new InitializationOptions();
            options.SetProfile("p" + UnityEngine.Random.Range(0, 1000000));
            await UnityServices.InitializeAsync(options);
        }
        if (!AuthenticationService.Instance.IsSignedIn)
            await AuthenticationService.Instance.SignInAnonymouslyAsync();
    }

    /// <summary>
    /// Yeni oda kurmadan / katılmadan önce temizlik: bu oyuncunun hâlâ üyesi göründüğü eski oturumlardan çık
    /// ve NetworkManager tamamen kapansın. Yoksa "player is already a member of the lobby",
    /// "lobby is full" ya da "Failed to start NetworkManager" hataları çıkar.
    /// </summary>
    async System.Threading.Tasks.Task CleanupBeforeConnect()
    {
        session = null;
        var leftovers = new List<ISession>(MultiplayerService.Instance.Sessions.Values);
        foreach (var s in leftovers)
        {
            try { await s.LeaveAsync(); }
            catch (Exception e) { Debug.LogWarning("Eski oturumdan çıkış: " + e.Message); }
        }
        if (nm.IsListening && !nm.ShutdownInProgress) nm.Shutdown();
        float until = Time.realtimeSinceStartup + 5f;
        while ((nm.ShutdownInProgress || nm.IsListening) && Time.realtimeSinceStartup < until)
            await System.Threading.Tasks.Task.Delay(50);
    }

    static bool Has(Exception e, string text) =>
        e.Message != null && e.Message.IndexOf(text, StringComparison.OrdinalIgnoreCase) >= 0;

    /// <summary>Hata mesajını oyuncunun anlayacağı dile çevir.</summary>
    static string Friendly(Exception e)
    {
        if (Has(e, "full")) return "Oda dolu.";
        if (Has(e, "not found") || Has(e, "404")) return "Bu kodla açık oda bulunamadı. Kodu kontrol et.";
        if (Has(e, "already a member")) return "Zaten bu odadasın görünüyor, birkaç saniye sonra tekrar dene.";
        if (Has(e, "Failed to start")) return "Ağ başlatılamadı. Oyunu kapatıp açıp tekrar dene.";
        return e.Message;
    }

    public async void CreateCodeSession()
    {
        if (busy) return;
        busy = true;
        status = "Oda kuruluyor...";
        try
        {
            await EnsureSignedIn();
            await CleanupBeforeConnect();
            PlayerSlots.Clear();
            nm.ConnectionApprovalCallback = Approve;
            nm.NetworkConfig.ConnectionApproval = true;
            // Lobide 2 yedek yer: bağlantısı kopup lobiden düşmemiş "hayalet" üyeler yüzünden gerçek oyuncu
            // "lobby is full" alıp dışarıda kalmasın. Oyuncu sayısını yine onay (PlayerSlots, en çok 4) sınırlar.
            var options = new SessionOptions { MaxPlayers = PlayerSlots.Max + 2 }.WithRelayNetwork();
            session = await MultiplayerService.Instance.CreateSessionAsync(options);
            status = "";
        }
        catch (Exception e)
        {
            status = "Oda kurulamadı: " + Friendly(e);
            Debug.LogException(e);
        }
        busy = false;
    }

    public async void JoinCodeSession()
    {
        string code = joinCodeInput.Trim().ToUpperInvariant();
        if (busy || code.Length == 0) return;
        busy = true;
        status = "Odaya katılınıyor...";
        for (int attempt = 0; attempt < 2; attempt++)
        {
            try
            {
                await EnsureSignedIn();
                await CleanupBeforeConnect();
                session = await MultiplayerService.Instance.JoinSessionByCodeAsync(code);
                status = "";
                break;
            }
            catch (Exception e)
            {
                Debug.LogException(e);
                // Önceki deneme lobide üyelik bırakmışsa ya da ağ yöneticisi kapanmamışsa: temizleyip bir kez daha dene
                if (attempt == 0 && (Has(e, "already a member") || Has(e, "Failed to start")))
                {
                    status = "Tekrar deneniyor...";
                    await System.Threading.Tasks.Task.Delay(1500);
                    continue;
                }
                status = "Katılınamadı: " + Friendly(e);
                break;
            }
        }
        busy = false;
    }

    public async void Leave()
    {
        if (session != null)
        {
            var s = session;
            session = null;
            try { await s.LeaveAsync(); }
            catch (Exception e) { Debug.LogWarning("Oturumdan çıkış: " + e.Message); }
        }
        if (nm.IsListening) nm.Shutdown();
        status = "";
    }

    static async void LeaveQuietly(ISession s)
    {
        try { await s.LeaveAsync(); }
        catch (Exception e) { Debug.LogWarning("Oturumdan çıkış: " + e.Message); }
    }

    bool ParsePort()
    {
        if (ushort.TryParse(portText, out port)) return true;
        status = "Port geçersiz.";
        return false;
    }

    void Approve(NetworkManager.ConnectionApprovalRequest request, NetworkManager.ConnectionApprovalResponse response)
    {
        int s = PlayerSlots.Assign(request.ClientNetworkId);
        if (s < 0)
        {
            response.Approved = false;
            response.Reason = "Oda dolu (4/4).";
            return;
        }
        response.Approved = true;
        response.CreatePlayerObject = true;
        response.Position = PlayerSlots.SpawnPosition(s);
        response.Rotation = PlayerSlots.SpawnRotation;
    }

    void OnClientDisconnect(ulong clientId)
    {
        if (nm.IsServer)
        {
            PlayerSlots.Release(clientId);
        }
        else if (clientId == nm.LocalClientId || !nm.IsConnectedClient)
        {
            // Bağlantı koptuysa lobiden de çık: yoksa lobide "hayalet" üye kalır, yeniden katılırken
            // "already a member" / "lobby is full" hatası çıkar.
            var s = session;
            session = null;
            if (s != null) LeaveQuietly(s);
            string reason = nm.DisconnectReason;
            status = string.IsNullOrEmpty(reason) ? "Bağlantı koptu / host bulunamadı." : "Bağlantı reddedildi: " + reason;
        }
    }

    // ---------------- Menü ----------------

    void OnGUI()
    {
        if (GameUI.Active) return; // yeni kış arayüzü açık
        if (titleStyle == null)
        {
            titleStyle = new GUIStyle(GUI.skin.label) { fontSize = 28, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            textStyle = new GUIStyle(GUI.skin.label) { fontSize = 17, wordWrap = true };
            buttonStyle = new GUIStyle(GUI.skin.button) { fontSize = 18 };
            fieldStyle = new GUIStyle(GUI.skin.textField) { fontSize = 18 };
            codeStyle = new GUIStyle(GUI.skin.label) { fontSize = 30, fontStyle = FontStyle.Bold, wordWrap = false, clipping = TextClipping.Overflow };
        }

        if (!nm.IsClient && !nm.IsServer) DrawMenu();
        else DrawSessionPanel();
    }

    void DrawMenu()
    {
        float w = 460f, h = 470f;
        var r = new Rect((Screen.width - w) * 0.5f, (Screen.height - h) * 0.5f, w, h);
        GUI.Box(r, GUIContent.none);
        GUILayout.BeginArea(new Rect(r.x + 20, r.y + 15, w - 40, h - 30));

        GUILayout.Label("KARTOPU YARIŞI", titleStyle, GUILayout.Height(40));
        GUILayout.Space(4);

        GUI.enabled = !busy;
        GUILayout.Label("Kodla oyna (internet)", textStyle);
        if (GUILayout.Button("Oda Kur", buttonStyle, GUILayout.Height(42))) CreateCodeSession();
        GUILayout.BeginHorizontal();
        joinCodeInput = GUILayout.TextField(joinCodeInput, 12, fieldStyle, GUILayout.Height(36), GUILayout.Width(200));
        if (GUILayout.Button("Kodla Katıl", buttonStyle, GUILayout.Height(36))) JoinCodeSession();
        GUILayout.EndHorizontal();

        GUILayout.Space(14);
        GUILayout.Label("IP ile oyna (aynı ağ / yedek)", textStyle);
        GUILayout.BeginHorizontal();
        if (GUILayout.Button("Host Ol", buttonStyle, GUILayout.Height(34), GUILayout.Width(120))) StartHost();
        address = GUILayout.TextField(address, fieldStyle, GUILayout.Height(34));
        portText = GUILayout.TextField(portText, fieldStyle, GUILayout.Width(64), GUILayout.Height(34));
        GUILayout.EndHorizontal();
        if (GUILayout.Button("IP ile Katıl", buttonStyle, GUILayout.Height(34))) StartClient();
        GUI.enabled = true;

        GUILayout.Space(8);
        GUILayout.Label("Bu bilgisayarın IP'si: " + (localIps.Length > 0 ? string.Join(", ", localIps) : "bulunamadı"), textStyle);
        if (!string.IsNullOrEmpty(status)) GUILayout.Label(status, textStyle);

        GUILayout.EndArea();
    }

    void DrawSessionPanel()
    {
        var race = RaceManager.Instance;
        var r = new Rect(16, 16, 330, (nm.IsServer ? 250 : 150) + (session != null ? 70 : 0));
        GUI.Box(r, GUIContent.none);
        GUILayout.BeginArea(new Rect(r.x + 12, r.y + 8, r.width - 24, r.height - 16));

        string role = nm.IsHost ? "HOST" : "İSTEMCİ";
        GUILayout.Label($"{role}   •   Oyuncu: {SnowballNetwork.All.Count}/{PlayerSlots.Max}", textStyle);
        if (session != null)
        {
            GUILayout.Label("Oda kodu (arkadaşlarına ver):", textStyle);
            GUILayout.BeginHorizontal();
            GUILayout.Label(session.Code, codeStyle, GUILayout.Height(40));
            if (GUILayout.Button("Kopyala", GUILayout.Width(80), GUILayout.Height(32)))
                GUIUtility.systemCopyBuffer = session.Code;
            GUILayout.EndHorizontal();
        }
        else if (nm.IsHost && localIps.Length > 0)
            GUILayout.Label($"Katılmak için IP: {localIps[0]}  (port {port})", textStyle);
        if (race) GUILayout.Label("Durum: " + StateName(race.State), textStyle);
        if (!nm.IsServer && !nm.IsConnectedClient) GUILayout.Label(status, textStyle);

        if (nm.IsServer && race)
        {
            GUILayout.Space(4);
            if (race.State == RaceState.Lobi)
            {
                if (GUILayout.Button("Yarışı Başlat", buttonStyle, GUILayout.Height(36))) race.ServerStartRace();
            }
            else
            {
                if (GUILayout.Button("Yeniden Başlat", buttonStyle, GUILayout.Height(32))) race.ServerStartRace();
                if (GUILayout.Button("Lobiye Dön", buttonStyle, GUILayout.Height(32))) race.ServerBackToLobby();
            }
        }

        GUILayout.Space(4);
        if (GUILayout.Button("Bağlantıyı Kes", buttonStyle, GUILayout.Height(30))) Leave();
        GUILayout.EndArea();
    }

    static string StateName(RaceState s) => s switch
    {
        RaceState.Lobi => "Lobi",
        RaceState.GeriSayim => "Geri sayım",
        RaceState.Yaris => "Yarış",
        RaceState.Bitti => "Bitti (sonuçlar)",
        _ => s.ToString(),
    };

    static string[] FindLocalIPv4()
    {
        var list = new List<string>();
        try
        {
            foreach (var ip in Dns.GetHostEntry(Dns.GetHostName()).AddressList)
                if (ip.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(ip))
                    list.Add(ip.ToString());
        }
        catch { /* ağ yoksa boş kalır */ }
        return list.ToArray();
    }
}
