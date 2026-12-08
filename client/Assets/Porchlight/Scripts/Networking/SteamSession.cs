using System;
using System.Text;
using UnityEngine;
#if !DISABLESTEAMWORKS
using Steamworks;
#endif

namespace Porchlight.Client.Networking
{
    /// <summary>
    /// The player's Steam sign-in, through Steamworks.NET. <see cref="TryStart"/>
    /// starts the Steam API if Steam is running and knows this app (a build
    /// launched from Steam, or the Editor with <c>steam_appid.txt</c> in the
    /// project folder), and otherwise returns null so the game falls back to
    /// a development identity. <c>-dev</c> on the command line skips Steam,
    /// for a second local client signed in as someone else.
    ///
    /// The server checks who the player is from a Steam Web API ticket made
    /// for the identity <see cref="WebApiIdentity"/>; see <see cref="RequestTicket"/>.
    /// </summary>
    public sealed class SteamSession : MonoBehaviour
    {
        /// <summary>Must match <c>auth.SteamIdentity</c> on the server.</summary>
        public const string WebApiIdentity = "porchlight";

        const float TicketTimeoutSeconds = 10f;

        /// <summary>The player's Steam display name, as their Steam client has it.</summary>
        public string PersonaName { get; private set; }

        /// <summary>The player's 64-bit Steam ID.</summary>
        public ulong SteamId { get; private set; }

        /// <summary>
        /// The player's Steam avatar (184 x 184), or null until Steam has it.
        /// Steam may fetch it after sign-in; <see cref="AvatarLoaded"/> fires then.
        /// </summary>
        public Texture2D Avatar { get; private set; }

        /// <summary>Raised once, on the main thread, when <see cref="Avatar"/> is set.</summary>
        public event Action AvatarLoaded;

#if !DISABLESTEAMWORKS
        Callback<GetTicketForWebApiResponse_t> ticketCallback;
        Callback<AvatarImageLoaded_t> avatarCallback;
        HAuthTicket ticket = HAuthTicket.Invalid;
        Action<string> pending;
        float pendingSince;

        /// <summary>Starts Steam on <paramref name="host"/>, or returns null if it can't be used.</summary>
        public static SteamSession TryStart(GameObject host)
        {
            if (DevIdentity.HasFlag("-dev")) return null;
            try
            {
                if (!Packsize.Test())
                {
                    Debug.LogWarning("Steamworks.NET was built for the wrong platform; signing in with a development identity.");
                    return null;
                }
                if (SteamAPI.InitEx(out var why) != ESteamAPIInitResult.k_ESteamAPIInitResult_OK)
                {
                    Debug.Log($"Steam isn't available ({why}); signing in with a development identity.");
                    return null;
                }
            }
            catch (DllNotFoundException e)
            {
                Debug.LogWarning($"Couldn't load the Steam API ({e.Message}); signing in with a development identity.");
                return null;
            }

            var session = host.AddComponent<SteamSession>();
            session.SteamId = SteamUser.GetSteamID().m_SteamID;
            var persona = SteamFriends.GetPersonaName();
            session.PersonaName = string.IsNullOrWhiteSpace(persona) ? "Neighbor" : persona.Trim();
            session.ticketCallback = Callback<GetTicketForWebApiResponse_t>.Create(session.OnTicket);
            session.avatarCallback = Callback<AvatarImageLoaded_t>.Create(session.OnAvatarLoaded);
            session.LoadAvatar(SteamFriends.GetLargeFriendAvatar(new CSteamID(session.SteamId)));
            Debug.Log($"Signed in to Steam as {session.PersonaName}.");
            return session;
        }

        /// <summary>
        /// Asks Steam for a new Web API ticket and calls <paramref name="done"/>
        /// on the main thread with it hex encoded, or with null if Steam didn't
        /// give one. Each connection attempt uses a fresh ticket; the last one
        /// is cancelled.
        /// </summary>
        public void RequestTicket(Action<string> done)
        {
            Finish(null); // a request still waiting gets nothing
            CancelTicket();
            pending = done;
            pendingSince = Time.unscaledTime;
            ticket = SteamUser.GetAuthTicketForWebApi(WebApiIdentity);
            if (ticket == HAuthTicket.Invalid) Finish(null);
        }

        void OnTicket(GetTicketForWebApiResponse_t response)
        {
            if (response.m_hAuthTicket != ticket || pending == null) return;
            if (response.m_eResult != EResult.k_EResultOK)
            {
                Debug.LogWarning($"Steam didn't give a sign-in ticket: {response.m_eResult}");
                Finish(null);
                return;
            }
            var hex = new StringBuilder(response.m_cubTicket * 2);
            for (var i = 0; i < response.m_cubTicket; i++) hex.Append(response.m_rgubTicket[i].ToString("x2"));
            Finish(hex.ToString());
        }

        // Steam's image handles: 0 means no avatar, -1 that it is still being
        // fetched (AvatarImageLoaded_t follows).
        void LoadAvatar(int image)
        {
            if (image <= 0 || Avatar != null) return;
            if (!SteamUtils.GetImageSize(image, out var width, out var height) || width == 0 || height == 0) return;
            var w = (int)width;
            var h = (int)height;
            var rgba = new byte[w * h * 4];
            if (!SteamUtils.GetImageRGBA(image, rgba, rgba.Length)) return;

            // Steam's rows run top to bottom; a texture's run bottom to top.
            var flipped = new byte[rgba.Length];
            var row = w * 4;
            for (var y = 0; y < h; y++) Buffer.BlockCopy(rgba, y * row, flipped, (h - 1 - y) * row, row);
            var texture = new Texture2D(w, h, TextureFormat.RGBA32, false)
            {
                name = "SteamAvatar",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
            };
            texture.LoadRawTextureData(flipped);
            texture.Apply(false, true);
            Avatar = texture;
            AvatarLoaded?.Invoke();
        }

        void OnAvatarLoaded(AvatarImageLoaded_t loaded)
        {
            if (loaded.m_steamID.m_SteamID == SteamId) LoadAvatar(loaded.m_iImage);
        }

        void Finish(string hex)
        {
            var done = pending;
            pending = null;
            done?.Invoke(hex);
        }

        void Update()
        {
            SteamAPI.RunCallbacks();
            if (pending != null && Time.unscaledTime - pendingSince > TicketTimeoutSeconds)
            {
                Debug.LogWarning("Steam took too long to give a sign-in ticket.");
                Finish(null);
            }
        }

        void CancelTicket()
        {
            if (ticket == HAuthTicket.Invalid) return;
            SteamUser.CancelAuthTicket(ticket);
            ticket = HAuthTicket.Invalid;
        }

        void OnDestroy()
        {
            pending = null;
            CancelTicket();
            ticketCallback?.Dispose();
            avatarCallback?.Dispose();
            if (Avatar != null) Destroy(Avatar);
            SteamAPI.Shutdown();
        }
#else
        public static SteamSession TryStart(GameObject host) => null;
        public void RequestTicket(Action<string> done) => done(null);
#endif
    }
}
