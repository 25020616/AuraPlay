using System;
using System.Collections.Generic;
using System.IO;
using System.Web.Script.Serialization;

namespace AuraPlay
{
    internal static class AppPaths
    {
        public const string MutexName = "Global\\GiaHuy_AuraPlay_SingleInstance_v1";

        public static string DataDir
        {
            get
            {
                string dir = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "AuraPlay");
                Directory.CreateDirectory(dir);
                return dir;
            }
        }

        public static string CacheDir
        {
            get
            {
                string dir = Path.Combine(DataDir, "cache");
                Directory.CreateDirectory(dir);
                return dir;
            }
        }

        public static string SettingsFile => Path.Combine(DataDir, "settings.json");
        public static string WebView2DataDir => Path.Combine(DataDir, "WebView2");
    }

    internal static class JsonUtil
    {
        private static JavaScriptSerializer CreateSerializer()
        {
            return new JavaScriptSerializer { MaxJsonLength = 32 * 1024 * 1024 };
        }

        public static string Serialize(object obj)
        {
            return CreateSerializer().Serialize(obj);
        }

        public static T Deserialize<T>(string json)
        {
            return CreateSerializer().Deserialize<T>(json);
        }

        public static Dictionary<string, object> DeserializeDict(string json)
        {
            return CreateSerializer().Deserialize<Dictionary<string, object>>(json)
                   ?? new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
        }
    }

    public sealed class TrackHistoryItem
    {
        public string key { get; set; } = "";
        public string title { get; set; } = "";
        public string artist { get; set; } = "";
        public string album { get; set; } = "";
        public string artworkUrl { get; set; } = "";
        public string spotifyUri { get; set; } = "";
        public string previewUrl { get; set; } = "";
        public long durationMs { get; set; }
        public long playedAtMs { get; set; }
        public PaletteDto palette { get; set; }
    }

    public sealed class PaletteDto
    {
        public string primary { get; set; } = "#a6a9b2";
        public string secondary { get; set; } = "#191a1e";
        public string accent { get; set; } = "#e0e2e8";
    }

    public sealed class LyricWordDto
    {
        public long startMs { get; set; }
        public long endMs { get; set; }
        public string text { get; set; } = "";
        public bool spaceAfter { get; set; } = true;
    }

    public sealed class LyricLineDto
    {
        public long timeMs { get; set; }
        public long endMs { get; set; }
        public string text { get; set; } = "";
        public List<LyricWordDto> words { get; set; }
    }

    public sealed class SourceItemDto
    {
        public string id { get; set; } = "";
        public string name { get; set; } = "";
        public string appId { get; set; } = "";
        public bool active { get; set; }
        public bool playing { get; set; }
    }

    public sealed class MediaStateDto
    {
        public bool connected { get; set; }
        public bool spotifyRunning { get; set; }
        public string sourceId { get; set; } = "spotify";
        public string sourceName { get; set; } = "Spotify";
        public string sourceAppId { get; set; } = "";
        public bool isPlaying { get; set; }
        public string status { get; set; } = "Closed";
        public string trackKey { get; set; } = "";
        public string title { get; set; } = "";
        public string artist { get; set; } = "";
        public string album { get; set; } = "";
        public string artworkUrl { get; set; } = "";
        public long positionMs { get; set; }
        public long durationMs { get; set; }
        public long updatedAtMs { get; set; }
        public bool shuffle { get; set; }
        public string repeatMode { get; set; } = "None";
        public int volume { get; set; } = 100;
        public bool muted { get; set; }
        public bool volumeAvailable { get; set; }
        public PaletteDto palette { get; set; } = new PaletteDto();
        public string lyricsStatus { get; set; } = "none";
        public bool wordSynced { get; set; }
        public string lyricsSource { get; set; } = "";
        public List<LyricLineDto> lyrics { get; set; } = new List<LyricLineDto>();
        public string plainLyrics { get; set; } = "";
        public string musicVideoUrl { get; set; } = "";
        public List<SourceItemDto> sessions { get; set; } = new List<SourceItemDto>();
    }

    public sealed class SearchTrackDto
    {
        public string id { get; set; } = "";
        public string title { get; set; } = "";
        public string artist { get; set; } = "";
        public string album { get; set; } = "";
        public string artworkUrl { get; set; } = "";
        public string previewUrl { get; set; } = "";
        public string spotifyUri { get; set; } = "";
        public long durationMs { get; set; }
        public string spotifyQuery { get; set; } = "";
    }

    public sealed class SearchArtistDto
    {
        public string id { get; set; } = "";
        public string name { get; set; } = "";
        public string imageUrl { get; set; } = "";
        public string genre { get; set; } = "";
    }

    public sealed class SearchPlaylistDto
    {
        public string id { get; set; } = "";
        public string title { get; set; } = "";
        public string creator { get; set; } = "";
        public string artworkUrl { get; set; } = "";
        public int trackCount { get; set; }
        public string source { get; set; } = "deezer"; // deezer | spotify | saved
        public string spotifyUri { get; set; } = "";
    }

    public sealed class PlaylistDetailDto
    {
        public string id { get; set; } = "";
        public string title { get; set; } = "";
        public string creator { get; set; } = "";
        public string artworkUrl { get; set; } = "";
        public string source { get; set; } = "deezer";
        public string spotifyUri { get; set; } = "";
        public List<SearchTrackDto> tracks { get; set; } = new List<SearchTrackDto>();
    }

    public sealed class SearchResponseDto
    {
        public string query { get; set; } = "";
        public List<SearchTrackDto> tracks { get; set; } = new List<SearchTrackDto>();
        public List<SearchArtistDto> artists { get; set; } = new List<SearchArtistDto>();
        public List<SearchPlaylistDto> playlists { get; set; } = new List<SearchPlaylistDto>();
    }

    public sealed class AppSettings
    {
        public string sourceFilter { get; set; } = "spotify";
        public string backdropMode { get; set; } = "auto";      // auto | fluid | album | video
        public string colorTheme { get; set; } = "theme";       // theme | vibe | hybrid | navy
        public string vibeMode { get; set; } = "auto";          // auto | chill | groove | rock
        public bool brandCollapsed { get; set; } = false;
        public string lyricStyle { get; set; } = "auto";        // auto (Hybrid Word+Line) | line | vocal
        public int lyricOffsetMs { get; set; } = 0;             // default global sync offset (-4000..+4000)
        public Dictionary<string, int> trackOffsets { get; set; } = new Dictionary<string, int>();
        public int bgDim { get; set; } = 32;                    // 0..75% background dim overlay
        public int bgBlur { get; set; } = 1;                    // 0..16px background blur
        public bool startWithWindows { get; set; } = false;
        public string customVideoPath { get; set; } = "";
        public string customVideoName { get; set; } = "";
        public bool showClock { get; set; } = true;
        public bool clock24Hour { get; set; } = false;
        public bool showLyrics { get; set; } = true;
        public bool showEdgeGlow { get; set; } = true;
        public bool showQueue { get; set; } = true;
        public bool wallpaperEnabled { get; set; } = false;
        public bool wallpaperShowLyrics { get; set; } = true;
        public bool wallpaperShowClock { get; set; } = true;
        public bool miniAlwaysOnTop { get; set; } = true;
        public int miniX { get; set; } = -99999;
        public int miniY { get; set; } = -99999;
        public string activeViewMode { get; set; } = "stage";   // stage | mini
        public string language { get; set; } = "en";            // en (default) | vi
        public int settingsVersion { get; set; } = 3;
        public string spotifyClientId { get; set; } = "";
        public string spotifyAccessToken { get; set; } = "";
        public string spotifyRefreshToken { get; set; } = "";
        public long spotifyTokenExpiresAtMs { get; set; } = 0;
        public string spotifyUserName { get; set; } = "";
        public List<TrackHistoryItem> recentTracks { get; set; } = new List<TrackHistoryItem>();
        public List<SearchPlaylistDto> savedPlaylists { get; set; } = new List<SearchPlaylistDto>();

        public static AppSettings Load()
        {
            try
            {
                if (File.Exists(AppPaths.SettingsFile))
                {
                    var s = JsonUtil.Deserialize<AppSettings>(File.ReadAllText(AppPaths.SettingsFile));
                    if (s != null)
                    {
                        if (s.recentTracks == null) s.recentTracks = new List<TrackHistoryItem>();
                        if (s.savedPlaylists == null) s.savedPlaylists = new List<SearchPlaylistDto>();
                        if (s.trackOffsets == null) s.trackOffsets = new Dictionary<string, int>();
                        if (string.IsNullOrEmpty(s.lyricStyle)) s.lyricStyle = "auto";
                        // Migrate older configs cleanly to latest defaults
                        bool changed = false;
                        if (s.settingsVersion < 2)
                        {
                            s.colorTheme = "theme";
                            s.language = "en";
                            changed = true;
                        }
                        if (s.settingsVersion < 3)
                        {
                            if (s.lyricOffsetMs == 150) s.lyricOffsetMs = 0; // Reset old +150ms drift default to exact 0ms!
                            s.settingsVersion = 3;
                            changed = true;
                        }
                        if (changed) s.Save();
                        return s;
                    }
                }
            }
            catch { }
            return new AppSettings();
        }

        public void Save()
        {
            try
            {
                File.WriteAllText(AppPaths.SettingsFile, JsonUtil.Serialize(this));
            }
            catch { }
        }
    }
}
