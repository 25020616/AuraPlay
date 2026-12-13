(() => {
  'use strict';

  const params = new URLSearchParams(location.search);
  const IS_WALLPAPER = params.get('mode') === 'wallpaper';
  if (IS_WALLPAPER) {
    document.body.classList.remove('mode-stage');
    document.body.classList.add('mode-wallpaper');
  }

  const host = window.chrome && window.chrome.webview;
  const post = (msg) => {
    try { host && host.postMessage(msg); } catch {}
  };

  // Curated fallback items (real artwork is fetched automatically if user has fewer than 5 recent tracks!)
  const CURATED_DEMO_TRACKS = [
    { key: 'cur_1', title: 'In My Feelings', artist: 'Drake', album: 'Scorpion', artworkUrl: '', palette: { primary: '#5e88f6', secondary: '#14254a', accent: '#a9c8ff' } },
    { key: 'cur_2', title: 'Starboy', artist: 'The Weeknd', album: 'Starboy', artworkUrl: '', palette: { primary: '#7498f4', secondary: '#1a2854', accent: '#c2d8ff' } },
    { key: 'cur_3', title: 'Blinding Lights', artist: 'The Weeknd', album: 'After Hours', artworkUrl: '', palette: { primary: '#818cf8', secondary: '#1c1d4c', accent: '#c7d2fe' } },
    { key: 'cur_4', title: 'Midnight City', artist: 'M83', album: 'Hurry Up, We\'re Dreaming', artworkUrl: '', palette: { primary: '#6f7ff2', secondary: '#171c45', accent: '#b9c6ff' } },
    { key: 'cur_5', title: 'Sweater Weather', artist: 'The Neighbourhood', album: 'I Love You.', artworkUrl: '', palette: { primary: '#7b8ff5', secondary: '#1a2244', accent: '#a9c8ff' } }
  ];

  // App reactive state
  let state = {
    connected: false,
    spotifyRunning: false,
    isPlaying: false,
    sourceId: 'spotify',
    sourceName: 'Spotify',
    trackKey: '',
    title: '',
    artist: '',
    album: '',
    artworkUrl: '',
    positionMs: 0,
    durationMs: 0,
    updatedAtMs: Date.now(),
    shuffle: false,
    repeatMode: 'None',
    volume: 100,
    muted: false,
    palette: { primary: '#a6a9b2', secondary: '#191a1e', accent: '#e0e2e8' },
    lyricsStatus: 'none',
    wordSynced: false,
    lyricsSource: '',
    lyrics: [],
    plainLyrics: '',
    musicVideoUrl: ''
  };

  let settings = {
    sourceFilter: 'spotify',
    backdropMode: 'auto',
    colorTheme: 'theme',
    vibeMode: 'auto',
    brandCollapsed: false,
    lyricStyle: 'auto',
    lyricOffsetMs: 0,
    trackOffsets: {},
    bgDim: 32,
    bgBlur: 1,
    startWithWindows: false,
    customVideoName: '',
    showClock: true,
    clock24Hour: false,
    showLyrics: true,
    showEdgeGlow: true,
    showQueue: true,
    wallpaperEnabled: false,
    language: 'en',
    recentTracks: [],
    savedPlaylists: []
  };

  const I18N = {
    en: {
      wallpaperOff: 'Wallpaper',
      wallpaperOn: 'Wallpaper: ON',
      wpStatusOff: 'Off',
      wpStatusOn: (m) => `Active (${m})`,
      backdrop: 'Backdrop',
      bdAuto: 'Auto Theme',
      bdAlbum: 'Art Focus',
      bdFluid: 'Fluid Aura',
      bdVideo: 'Local Video',
      pickVideo: 'Choose video (.mp4 / .webm)',
      vibe: 'Lyric Motion',
      vibeAuto: 'Auto Beat',
      vibeChill: 'Chill',
      vibeGroove: 'Groove',
      vibeRock: 'Heavy',
      color: 'Adaptive Color',
      colTheme: 'Theme',
      colVibe: 'Vibe',
      colHybrid: 'Hybrid',
      colNavy: 'Navy',
      lyricStyle: 'Lyric Style',
      lsAuto: 'Auto',
      lsLine: 'Line Glow',
      lsVocal: 'Vocal Sweep',
      wordSyncTag: 'Word-Sync',
      sync: 'Lyric Sync (Track)',
      reload: '↻ Reload',
      dim: 'Dim',
      blur: 'Blur',
      lyrics: 'Lyrics',
      lyricsOn: 'Lyrics: Shown',
      lyricsOff: 'Lyrics: Hidden',
      instrumental: 'Instrumental Track',
      noLyrics: 'Lyric Not Found',
      loadingLyrics: 'Loading lyrics...',
      premiumReq: 'Spotify Premium required for remote track play',
      noDevice: 'Play a song in Spotify once to wake device',
      connectedAs: (u) => `Connected · ${u}`,
      connectBtn: 'Link',
      disconnectBtn: 'Unlink',
      connectSuccess: (u) => `Spotify Connected: ${u}`,
      connectFailed: 'Spotify Connect failed — check Client ID & Redirect URI',
      edgeGlow: 'Edge Glow',
      clock: 'Clock',
      shuffle: 'Shuffle',
      repeat: 'Repeat',
      repeat1: 'Repeat 1',
      repeatAll: 'Repeat All',
      autostart: 'On Login',
      noTrack: 'No Track Playing',
      spotifyPaused: 'Spotify Paused',
      spotifyConnect: 'Spotify Offline',
      openSpotify: 'Open Spotify',
      searchPlaceholder: 'Search songs, artists, or playlists...',
      searchEmpty: 'Search songs, artists, or explore playlists...',
      searching: 'Searching...',
      noResults: 'No results found.',
      tabAll: 'All',
      tabSongs: 'Songs',
      tabPlaylists: 'Playlists',
      tabLibrary: 'My Library',
      songsSec: 'Songs',
      artistsSec: 'Artists',
      playlistsSec: 'Playlists',
      featuredPlaylistsSec: 'Featured Playlists',
      myPlaylists: 'Your Spotify Playlists',
      libAddPlaceholder: 'Paste Spotify playlist link or type your playlist name...',
      libAddBtn: '+ Save',
      playBtn: '▶ Play',
      loadToWheel: 'Load to Wheel',
      loadedToWheel: (name) => `Loaded to wheel: ${name}`,
      saveBtn: '★ Save',
      savedBtn: '★ Saved',
      savedToast: (name) => `Saved to Library: ${name}`,
      removedToast: 'Removed from Library',
      recentMode: 'Recent',
      playlistMode: 'Playlist',
      continuePlaying: 'Continue Playing',
      loadingTracks: 'Loading tracks...',
      noTracksInPlaylist: 'Press Play to start directly in Spotify.',
      likedSongs: 'Liked Songs',
      likedSongsSub: 'Your Spotify Library',
      startingPlaylist: 'Starting playlist...',
      artistTopTracks: 'Top Tracks',
      startingSpotify: 'Switching track...',
      tracksCount: (n) => `${n} tracks`,
      live: 'Live',
      paused: 'Paused',
      idle: 'Spotify Idle',
      offline: 'Spotify Offline',
      volToast: (v) => v > 100 ? `Volume Boost: ${v}%` : `Spotify Volume: ${v}%`,
      syncDefault: 'Lyric Sync: 0s',
      reloadingLyrics: 'Reloading lyrics...',
      unsyncedBadge: 'Unsynced',
      openInSpotifyBtn: 'Open in Spotify',
      setupSyncBtn: 'Auto-Sync',
      notInQueueHint: 'Couldn\'t auto-switch — open in Spotify',
      autostartOn: 'Start with Windows: ON',
      autostartOff: 'Start with Windows: OFF',
      mutedOn: 'Spotify Muted',
      mutedOff: 'Spotify Unmuted',
      zenOn: 'Zen Mode: ON',
      zenOff: 'Zen Mode: OFF',
      copied: 'Copied to Clipboard',
      seekFwd: '+5s',
      seekBack: '-5s',
      vibeHeavyBadge: 'Heavy Beat',
      vibeGrooveBadge: 'Groove',
      vibeChillBadge: 'Chill'
    },
    vi: {
      wallpaperOff: 'Nền nhạc',
      wallpaperOn: 'Nền nhạc: BẬT',
      wpStatusOff: 'Đang tắt',
      wpStatusOn: (m) => `Đang bật (${m})`,
      backdrop: 'Chế độ nền',
      bdAuto: 'Tự động',
      bdAlbum: 'Ảnh bìa',
      bdFluid: 'Màu trôi',
      bdVideo: 'Video riêng',
      pickVideo: 'Chọn video (.mp4 / .webm)',
      vibe: 'Chuyển động chữ',
      vibeAuto: 'Theo nhịp',
      vibeChill: 'Chill',
      vibeGroove: 'Groove',
      vibeRock: 'Mạnh',
      color: 'Màu sắc UI',
      colTheme: 'Theo Theme',
      colVibe: 'Theo Vibe',
      colHybrid: 'Pha Navy',
      colNavy: 'Navy',
      lyricStyle: 'Kiểu Lyric',
      lsAuto: 'Tự động',
      lsLine: 'Sáng câu',
      lsVocal: 'Theo giọng',
      wordSyncTag: 'Khớp từng chữ',
      sync: 'Đồng bộ bài này',
      reload: '↻ Tải lại',
      dim: 'Độ tối',
      blur: 'Độ mờ',
      lyrics: 'Lời bài hát',
      lyricsOn: 'Lời bài hát: HIỆN',
      lyricsOff: 'Lời bài hát: ẨN',
      instrumental: 'Nhạc không lời',
      noLyrics: 'Không tìm thấy lời',
      loadingLyrics: 'Đang tìm lời bài hát...',
      premiumReq: 'Cần Spotify Premium để đổi bài từ xa',
      noDevice: 'Phát 1 bài trên Spotify để kích hoạt thiết bị',
      connectedAs: (u) => `Đã liên kết · ${u}`,
      connectBtn: 'Liên kết',
      disconnectBtn: 'Ngắt',
      connectSuccess: (u) => `Đã liên kết Spotify: ${u}`,
      connectFailed: 'Liên kết thất bại — kiểm tra Client ID & Redirect URI',
      edgeGlow: 'Viền sáng',
      clock: 'Đồng hồ',
      shuffle: 'Trộn bài',
      repeat: 'Lặp lại',
      repeat1: 'Lặp 1 bài',
      repeatAll: 'Lặp tất cả',
      autostart: 'Cùng Win',
      noTrack: 'Chưa phát nhạc',
      spotifyPaused: 'Spotify tạm dừng',
      spotifyConnect: 'Chưa mở Spotify',
      openSpotify: 'Mở Spotify',
      searchPlaceholder: 'Tìm bài hát, ca sĩ, playlist...',
      searchEmpty: 'Nhập tên bài hát, ca sĩ hoặc chọn playlist...',
      searching: 'Đang tìm...',
      noResults: 'Không tìm thấy kết quả.',
      tabAll: 'Tất cả',
      tabSongs: 'Bài hát',
      tabPlaylists: 'Playlist',
      tabLibrary: 'Thư viện',
      songsSec: 'Bài hát',
      artistsSec: 'Nghệ sĩ',
      playlistsSec: 'Playlist',
      featuredPlaylistsSec: 'Playlist gợi ý',
      myPlaylists: 'Playlist Spotify của bạn',
      libAddPlaceholder: 'Dán link playlist Spotify hoặc gõ tên playlist của bạn...',
      libAddBtn: '+ Lưu',
      playBtn: '▶ Phát',
      loadToWheel: 'Đưa vào cuộn',
      loadedToWheel: (name) => `Đã đưa vào cuộn: ${name}`,
      saveBtn: '★ Lưu',
      savedBtn: '★ Đã lưu',
      savedToast: (name) => `Đã lưu vào Thư viện: ${name}`,
      removedToast: 'Đã xóa khỏi Thư viện',
      recentMode: 'Gần đây',
      playlistMode: 'Playlist',
      continuePlaying: 'Continue Playing',
      loadingTracks: 'Đang tải danh sách bài...',
      noTracksInPlaylist: 'Nhấn Phát để mở trực tiếp trên Spotify.',
      likedSongs: 'Liked Songs',
      likedSongsSub: 'Thư viện Spotify của bạn',
      startingPlaylist: 'Đang mở playlist...',
      artistTopTracks: 'Bài hát nổi bật',
      startingSpotify: 'Đang chuyển bài...',
      tracksCount: (n) => `${n} bài`,
      live: 'Đang phát',
      paused: 'Tạm dừng',
      idle: 'Spotify chờ',
      offline: 'Spotify tắt',
      volToast: (v) => v > 100 ? `Khuếch đại: ${v}%` : `Âm lượng Spotify: ${v}%`,
      syncDefault: 'Đồng bộ Lyric: 0s',
      reloadingLyrics: 'Đang tải lại lời bài hát...',
      unsyncedBadge: 'Lời tĩnh',
      openInSpotifyBtn: 'Mở trên Spotify',
      setupSyncBtn: 'Tự đồng bộ',
      notInQueueHint: 'Không tự chuyển được — mở trên Spotify',
      autostartOn: 'Mở cùng Windows: BẬT',
      autostartOff: 'Mở cùng Windows: TẮT',
      mutedOn: 'Đã tắt tiếng Spotify',
      mutedOff: 'Đã bật tiếng Spotify',
      zenOn: 'Chế độ Zen: BẬT',
      zenOff: 'Chế độ Zen: TẮT',
      copied: 'Đã sao chép',
      seekFwd: '+5s',
      seekBack: '-5s',
      vibeHeavyBadge: 'Nhịp mạnh',
      vibeGrooveBadge: 'Groove',
      vibeChillBadge: 'Chill'
    }
  };

  const langKey = () => (settings.language === 'vi' ? 'vi' : 'en');
  const tr = (key) => I18N[langKey()][key] ?? I18N.en[key] ?? key;

  let customVideoUrl = '';
  let wallpaperAttachMode = 'Off';
  let spotifyConnected = false;
  let spotifyUserName = '';
  let effectiveLyricLines = [];
  let pendingLaunchTrack = null;
  let activePopover = null;
  let isCoverFlowOpen = false;
  let coverFlowIndex = 0;
  let lastTrackKey = '';
  let lastLyricIdx = -2;
  let lastQueueSig = '';
  let lastClockStr = '';
  let lastDockTimeStr = '';
  let activeWordMeta = [];
  let activeBgSlot = 0;
  let currentVideoSrc = '';
  let searchSeq = 0;
  let searchTimer = null;
  let hubTab = 'all';
  let activeMood = 'slowed chill';
  let featuredPlaylists = [];
  let spotifyUserPlaylists = [];
  let lastSearchData = null;
  let currentDetail = null;
  let detailSeq = 0;
  let browseSeq = 0;
  let playlistsLoadedOnce = false;
  let playlistsLoading = false;
  let autoPlayDetailReqId = 0;
  let wheelMode = 'recent';
  let loadedWheelPlaylist = null;
  let launchToastTimer = null;
  let hudToastTimer = null;
  let fallbackBadgeFadeTimer = null;
  let fallbackBadgeHideTimer = null;
  let lastFallbackBadgeSig = '';
  let isDraggingVolume = false;
  let queueItemsCache = [];
  let wheelFocusedIndex = 0;
  let wheelTargetIdx = 0;
  let wheelPosFloat = 0;
  let wheelViewportH = 340;
  let wheelAnimating = false;
  let wheelLastAnimTs = 0;
  let wheelBusyUntil = 0;
  let lastWheelInteractionAt = 0;
  let wheelTouchpadAcc = 0;
  let wheelTouchpadResetTimer = null;
  let wheelDragActive = false;
  let wheelDragMoved = false;
  let wheelDragStartY = 0;
  let wheelDragStartPos = 0;
  let wheelDragLastY = 0;
  let wheelDragLastTs = 0;
  let wheelDragVelocity = 0;
  let lastRenderedOrderSig = '';
  let lastClickedQueueIdx = -1;
  let lastClickedQueueAt = 0;
  let isZenMode = false;

  // Monotonic performance.now() PLL Playback Clock (locked to Spotify within ±20ms, zero jump/drift!)
  let clockAnchorPosMs = 0;
  let clockAnchorPerfMs = performance.now();
  let clockIsPlaying = false;
  const QUEUE_ROW_H = 62;
  let lastSpriteColorKey = '';
  const particleSprite = document.createElement('canvas');
  particleSprite.width = 48;
  particleSprite.height = 48;
  const spriteCtx = particleSprite.getContext('2d');

  // Live WASAPI audio + real-time Vibe Intensity classifier
  let audioTarget = { bass: 0, mid: 0, treble: 0, energy: 0, flux: 0, bands: new Array(16).fill(0) };
  let audioSmooth = { bass: 0, mid: 0, treble: 0, energy: 0, flux: 0, bands: new Array(16).fill(0) };
  let vibeIntensity = 0.25;
  let vibeShake = { x: 0, y: 0, rot: 0, scale: 1 };
  let prevLyricShake = { x: 0, y: 0, scale: 1 };
  let nextLyricShake = { x: 0, y: 0, scale: 1 };
  let clockShake = { x: 0, y: 0, rot: 0, scale: 1 };
  let fluxHistory = [];
  let lastCanvasPaint = 0;
  let lastVideoSampleMs = 0;
  let lastPaletteBroadcastMs = 0;
  let videoPalette = null;
  let videoSampleBlocked = false;
  let desiredVideoSrc = '';
  let videoLastTime = -1;
  let videoLastProgressAt = 0;
  let videoStallRetries = 0;
  let lastRootPaletteRgb = null;
  let lastBroadcastHex = '';
  let lastVibeTierForColor = '';

  // Tiny offscreen 16x9 canvas for real-time Ambilight color extraction from live video frames!
  const vidSampleCanvas = document.createElement('canvas');
  vidSampleCanvas.width = 16;
  vidSampleCanvas.height = 9;
  const vidSampleCtx = vidSampleCanvas.getContext('2d', { willReadFrequently: true });

  const $ = (id) => document.getElementById(id);
  const brandEqBars = Array.from(document.querySelectorAll('#brandEq i'));
  const elBrandChip = $('brandChip');
  const elFluidCanvas = $('fluidCanvas');
  const elParticleCanvas = $('particleCanvas');
  const elBgA = $('albumBgA');
  const elBgB = $('albumBgB');
  const elVideo = $('videoBackdrop');
  const elEdgeAura = $('edgeAura');
  const elClockDate = $('clockDate');
  const elClockMotionShell = $('clockMotionShell');
  const elClockTime = $('clockTime');
  const elHudToast = $('hudToast');
  const elLiveBadge = $('liveBadge');
  const elLiveBadgeText = $('liveBadgeText');
  const elVibeBadge = $('vibeBadge');
  const elQueuePanel = $('queuePanel');
  const elQueueWheelWrap = $('queueWheelWrap');
  const elQueueList = $('queueList');
  const elQueueTitle = $('queueTitle');
  const elQueueSub = $('queueSubtitle');
  const elBtnQueueMode = $('btnQueueMode');
  const elReopenQueue = $('btnReopenQueue');
  const elLyricsStage = $('lyricsStage');
  const elLyricPrev = $('lyricPrev');
  const elLyricShell = $('lyricCurrentShell');
  const elLyricGhost = $('lyricGhost');
  const elLyricCurrent = $('lyricCurrent');
  const elLyricNext = $('lyricNext');
  const elPlainLyricsCard = $('plainLyricsCard');
  const elPlainLyricsTitle = $('plainLyricsTitle');
  const elPlainLyricsBadge = $('plainLyricsBadge');
  const elPlainLyricsBody = $('plainLyricsBody');
  const elFallback = $('editorialFallback');
  const elFallbackCoverWrap = $('fallbackCoverWrap');
  const elFallbackCover = $('fallbackCover');
  const elFallbackTitle = $('fallbackTitle');
  const elFallbackArtist = $('fallbackArtist');
  const elFallbackWave = $('fallbackWave');
  const elFallbackLyricBadge = $('fallbackLyricBadge');
  const elLaunchSpotifyBtn = $('btnLaunchSpotify');
  const elCoverFlowStage = $('coverflowStage');
  const elCoverFlowTrack = $('coverflowTrack');
  const elCfTitle = $('cfTitle');
  const elCfArtist = $('cfArtist');
  const elLaunchCard = $('launchCard');
  const elLaunchArt = $('launchArt');
  const elLaunchTitle = $('launchTitle');
  const elLaunchArtist = $('launchArtist');
  const elLaunchSpinner = $('launchSpinner');
  const elLaunchStatus = $('launchStatusText');
  const elLaunchActions = $('launchActions');

  const elDockArt = $('dockArt');
  const elDockTitle = $('dockTitle');
  const elDockArtist = $('dockArtist');
  const elDockTime = $('dockTime');
  const elDockProgress = $('dockProgress');
  const elDockProgressFill = $('dockProgressFill');
  const dockEqBars = Array.from(document.querySelectorAll('#dockMiniEq i'));

  const elSourcePopover = $('sourcePopover');
  const elSourceGlide = $('sourceGlidePill');
  const elSearchDrawer = $('searchDrawer');
  const elHubTabs = $('hubTabs');
  const elSearchResultsArea = $('searchResultsArea');
  const elMoodChipsRow = $('moodChipsRow');
  const elLibraryPanel = $('libraryPanel');
  const elLibAddInput = $('libAddInput');
  const elBtnLibAdd = $('btnLibAdd');
  const elLibraryPlaylistsGrid = $('libraryPlaylistsGrid');
  const elSearchInput = $('searchInput');
  const elBtnClearSearch = $('btnClearSearch');
  const elSearchEmpty = $('searchEmpty');
  const elSearchTopSec = $('searchTopSection');
  const elSearchTracksGrid = $('searchTracksGrid');
  const elSearchArtistsSec = $('searchArtistsSection');
  const elSearchArtistsRow = $('searchArtistsRow');
  const elSearchPlaylistsSec = $('searchPlaylistsSection');
  const elSearchPlaylistsGrid = $('searchPlaylistsGrid');
  const elHubDetailView = $('hubDetailView');
  const elBtnHubBack = $('btnHubBack');
  const elHubDetailArt = $('hubDetailArt');
  const elHubDetailTitle = $('hubDetailTitle');
  const elHubDetailSub = $('hubDetailSub');
  const elBtnDetailPlay = $('btnDetailPlay');
  const elBtnDetailLoadWheel = $('btnDetailLoadWheel');
  const elBtnDetailSave = $('btnDetailSave');
  const elHubDetailTracks = $('hubDetailTracks');
  const elStudioPopover = $('studioPopover');

  const elWpTag = $('wallpaperTag');
  const elWpArt = $('wpArt');
  const elWpTitle = $('wpTitle');
  const elWpArtist = $('wpArtist');
  const elWpVibeTag = $('wpVibeTag');
  const elWpProgressFill = $('wpProgressFill');
  const elWpVis = $('wpVisualizer');

  const waveBars = [];
  if (elFallbackWave) {
    for (let i = 0; i < 16; i++) {
      const sp = document.createElement('span');
      elFallbackWave.appendChild(sp);
      waveBars.push(sp);
    }
  }

  const wpVisBars = [];
  if (elWpVis) {
    for (let i = 0; i < 10; i++) {
      const sp = document.createElement('span');
      elWpVis.appendChild(sp);
      wpVisBars.push(sp);
    }
  }

  const FALLBACK_ART = 'data:image/svg+xml;utf8,' + encodeURIComponent(
    '<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 240 240">' +
    '<defs><linearGradient id="g" x1="0" y1="0" x2="1" y2="1"><stop offset="0%" stop-color="#2c2d33"/><stop offset="100%" stop-color="#101014"/></linearGradient></defs>' +
    '<rect width="240" height="240" fill="url(#g)"/>' +
    '<circle cx="120" cy="120" r="56" fill="none" stroke="#d4d6dc" stroke-opacity="0.32" stroke-width="3"/>' +
    '<circle cx="120" cy="120" r="14" fill="#d4d6dc" fill-opacity="0.5"/></svg>'
  );

  // =========================================================
  // 1. FLUID CANVAS + LUMINOUS FLOATING PARTICLES
  // =========================================================
  const ctx = elFluidCanvas.getContext('2d', { alpha: false });
  const pCtx = elParticleCanvas.getContext('2d');
  let cw = 1, ch = 1, pw = 1, ph = 1;
  let orbColors = [
    { r: 24, g: 24, b: 28 },
    { r: 152, g: 154, b: 160 },
    { r: 210, g: 212, b: 218 },
    { r: 16, g: 16, b: 20 }
  ];
  let targetOrbColors = orbColors.map((c) => ({ ...c }));

  let wallpaperThrottled = false;
  let lastAppliedBass = -1;
  let lastAppliedPulse = -1;
  let lastEqPaintMs = 0;
  let lastAudioVarMs = 0;
  let lastWordPaintMs = 0;
  let lastDockProgRatio = -1;
  let lastWpProgRatio = -1;
  let rafId = 0;
  let rafTimerId = 0;

  const particles = Array.from({ length: 20 }, () => ({
    x: Math.random(),
    y: Math.random(),
    r: 1.1 + Math.random() * 2.5,
    vy: 0.00018 + Math.random() * 0.00042,
    vx: (Math.random() - 0.5) * 0.00022,
    phase: Math.random() * Math.PI * 2,
    alpha: 0.16 + Math.random() * 0.34
  }));

  function hexToRgb(hex) {
    const h = (hex || '#a6a9b2').replace('#', '');
    if (h.length !== 6) return { r: 166, g: 169, b: 178 };
    const r = parseInt(h.slice(0, 2), 16);
    const g = parseInt(h.slice(2, 4), 16);
    const b = parseInt(h.slice(4, 6), 16);
    return {
      r: Number.isNaN(r) ? 166 : r,
      g: Number.isNaN(g) ? 169 : g,
      b: Number.isNaN(b) ? 178 : b
    };
  }

  function mixRgb(a, b, t) {
    return {
      r: Math.round(a.r + (b.r - a.r) * t),
      g: Math.round(a.g + (b.g - a.g) * t),
      b: Math.round(a.b + (b.b - a.b) * t)
    };
  }

  function rgbToHex(c) {
    const h = (n) => Math.max(0, Math.min(255, Math.round(n))).toString(16).padStart(2, '0');
    return '#' + h(c.r) + h(c.g) + h(c.b);
  }

  function resizeCanvases() {
    // Low-res bilinear GPU upscaling for soft aurora blobs (5x fewer pixels, identical visual softness!)
    const scale = 0.14;
    cw = Math.max(48, Math.floor(window.innerWidth * scale));
    ch = Math.max(48, Math.floor(window.innerHeight * scale));
    elFluidCanvas.width = cw;
    elFluidCanvas.height = ch;

    pw = Math.max(200, Math.floor(window.innerWidth * 0.34));
    ph = Math.max(120, Math.floor(window.innerHeight * 0.34));
    elParticleCanvas.width = pw;
    elParticleCanvas.height = ph;

    updateQueueWheelPadding();
  }
  resizeCanvases();
  window.addEventListener('resize', resizeCanvases);

  function sampleVideoFramePalette() {
    if (IS_WALLPAPER || videoSampleBlocked || !elVideo || !elVideo.classList.contains('is-playing') || elVideo.paused || elVideo.readyState < 2 || elVideo.videoWidth <= 0) {
      return false;
    }
    try {
      vidSampleCtx.drawImage(elVideo, 0, 0, 16, 9);
      const data = vidSampleCtx.getImageData(0, 0, 16, 9).data;
      let rW = 0, gW = 0, bW = 0, wSum = 0;
      let rAll = 0, gAll = 0, bAll = 0, chromaSum = 0, vividCount = 0;
      let bestScore = -1, bestR = 170, bestG = 174, bestB = 180;
      const totalPx = data.length / 4;

      for (let i = 0; i < data.length; i += 4) {
        const r = data[i], g = data[i + 1], b = data[i + 2];
        rAll += r; gAll += g; bAll += b;
        const mx = Math.max(r, g, b) / 255, mn = Math.min(r, g, b) / 255;
        const chroma = mx - mn;
        const lum = (mx + mn) * 0.5;
        const sat = chroma < 0.002 ? 0 : chroma / (1 - Math.abs(2 * lum - 1));
        chromaSum += chroma;
        if (chroma > 0.13 && sat > 0.24 && lum > 0.10 && lum < 0.90) vividCount++;
        const w = (0.10 + chroma * 3.8) * (lum > 0.06 && lum < 0.94 ? 1 : 0.2);
        rW += r * w; gW += g * w; bW += b * w; wSum += w;
        const sc = chroma * 2.4 + sat * 0.6 + (1 - Math.abs(lum - 0.52)) * 0.5;
        if (lum > 0.15 && lum < 0.88 && sc > bestScore) {
          bestScore = sc; bestR = r; bestG = g; bestB = b;
        }
      }

      if (wSum > 0) {
        let p, s, a;
        const avgChroma = chromaSum / totalPx;
        if (avgChroma < 0.075 && vividCount < totalPx * 0.08) {
          // Authentic monochrome video frame -> smoked obsidian & platinum silver (ZERO blue tint!)
          const avgLum = Math.round((rAll + gAll + bAll) / (3 * totalPx));
          const pVal = Math.max(148, Math.min(210, avgLum + 96));
          const sVal = Math.max(16, Math.min(32, Math.round(avgLum * 0.28) + 14));
          const aVal = Math.max(212, Math.min(244, pVal + 42));
          p = { r: pVal, g: pVal, b: pVal };
          s = { r: sVal, g: sVal, b: sVal };
          a = { r: aVal, g: aVal, b: aVal };
        } else {
          const lift = (v, amt) => Math.min(255, Math.round(v + (255 - v) * amt));
          const rawP = { r: rW / wSum, g: gW / wSum, b: bW / wSum };
          p = { r: lift(rawP.r, 0.16), g: lift(rawP.g, 0.16), b: lift(rawP.b, 0.16) };
          s = { r: Math.max(12, Math.round(rawP.r * 0.34)), g: Math.max(12, Math.round(rawP.g * 0.34)), b: Math.max(14, Math.round(rawP.b * 0.34)) };
          a = { r: lift(bestR, 0.34), g: lift(bestG, 0.34), b: lift(bestB, 0.34) };
        }
        if (videoPalette) {
          videoPalette = {
            primary: mixRgb(videoPalette.primary, p, 0.28),
            secondary: mixRgb(videoPalette.secondary, s, 0.28),
            accent: mixRgb(videoPalette.accent, a, 0.28)
          };
        } else {
          videoPalette = { primary: p, secondary: s, accent: a };
        }
        return true;
      }
    } catch {
      // Cross-origin video without CORS cannot read pixels; block further GPU readbacks for this video!
      videoSampleBlocked = true;
    }
    return false;
  }

  function getVibePaletteRgb(tier) {
    if (tier === 'rock') {
      return { primary: { r: 244, g: 88, b: 118 }, secondary: { r: 62, g: 18, b: 36 }, accent: { r: 255, g: 176, b: 158 } };
    }
    if (tier === 'groove') {
      return { primary: { r: 138, g: 126, b: 252 }, secondary: { r: 30, g: 26, b: 82 }, accent: { r: 198, g: 184, b: 255 } };
    }
    return { primary: { r: 78, g: 176, b: 244 }, secondary: { r: 16, g: 46, b: 78 }, accent: { r: 158, g: 230, b: 255 } };
  }

  function updatePaletteTargets(forceBroadcast) {
    const navyPrimary = { r: 116, g: 152, b: 244 };
    const navySecondary = { r: 26, g: 46, b: 92 };
    const navyAccent = { r: 169, g: 200, b: 255 };

    // Choose source: live video frame palette (when video is playing & readable) OR song album art palette
    const useVideo = !!videoPalette && elVideo && elVideo.classList.contains('is-playing');
    const srcP = useVideo ? videoPalette.primary : hexToRgb(state.palette?.primary);
    const srcS = useVideo ? videoPalette.secondary : hexToRgb(state.palette?.secondary);
    const srcA = useVideo ? videoPalette.accent : hexToRgb(state.palette?.accent);

    const mode = settings.colorTheme || 'theme';
    const tier = getEffectiveVibeTier();

    let p, s, a;
    if (mode === 'navy') {
      p = navyPrimary; s = navySecondary; a = navyAccent;
    } else if (mode === 'vibe') {
      const vp = getVibePaletteRgb(tier);
      p = vp.primary; s = vp.secondary; a = vp.accent;
    } else if (mode === 'hybrid') {
      p = mixRgb(navyPrimary, srcP, 0.54);
      s = mixRgb(navySecondary, srcS, 0.50);
      a = mixRgb(navyAccent, srcA, 0.50);
    } else {
      // 'theme' (or legacy 'album'): Live Video / Song Theme Color harmonized cleanly!
      p = srcP; s = srcS; a = srcA;
    }

    // Delta-gate :root CSS custom property writes so unchanged video frames NEVER trigger full-DOM backdrop-filter recalculations!
    if (!forceBroadcast && lastRootPaletteRgb) {
      const dp = Math.abs(p.r - lastRootPaletteRgb.p.r) + Math.abs(p.g - lastRootPaletteRgb.p.g) + Math.abs(p.b - lastRootPaletteRgb.p.b);
      const da = Math.abs(a.r - lastRootPaletteRgb.a.r) + Math.abs(a.g - lastRootPaletteRgb.a.g) + Math.abs(a.b - lastRootPaletteRgb.a.b);
      if (dp < 18 && da < 18) return;
    }
    lastRootPaletteRgb = { p: { ...p }, a: { ...a } };

    const pHex = rgbToHex(p), sHex = rgbToHex(s), aHex = rgbToHex(a);
    document.documentElement.style.setProperty('--aura-primary', pHex);
    document.documentElement.style.setProperty('--aura-secondary', sHex);
    document.documentElement.style.setProperty('--aura-accent', aHex);

    targetOrbColors = [s, p, a, mixRgb({ r: 10, g: 10, b: 12 }, s, 0.65)];

    // Forward live computed palette to Mini-Player & Wallpaper so ALL windows share live theme/video/vibe colors!
    const nowMs = Date.now();
    const sig = `${pHex}|${aHex}|${tier}`;
    if (!IS_WALLPAPER && host && (forceBroadcast || (sig !== lastBroadcastHex && nowMs - lastPaletteBroadcastMs > 280))) {
      lastBroadcastHex = sig;
      lastPaletteBroadcastMs = nowMs;
      post({ type: 'livePalette', primary: pHex, secondary: sHex, accent: aHex, vibeTier: tier });
    }
  }

  // =========================================================
  // 2. REAL-TIME MUSIC VIBE ENGINE (CHILL vs GROOVE vs ROCK)
  // =========================================================
  function getEffectiveVibeTier() {
    if (settings.vibeMode === 'chill') return 'chill';
    if (settings.vibeMode === 'groove') return 'groove';
    if (settings.vibeMode === 'rock') return 'rock';
    if (vibeIntensity >= 0.62) return 'rock';
    if (vibeIntensity >= 0.34) return 'groove';
    return 'chill';
  }

  function updateVibePhysics(now) {
    const lerp = 0.28;
    audioSmooth.bass += (audioTarget.bass - audioSmooth.bass) * lerp;
    audioSmooth.mid += (audioTarget.mid - audioSmooth.mid) * lerp;
    audioSmooth.treble += (audioTarget.treble - audioSmooth.treble) * lerp;
    audioSmooth.energy += (audioTarget.energy - audioSmooth.energy) * lerp;
    audioSmooth.flux += (audioTarget.flux - audioSmooth.flux) * 0.45;
    for (let i = 0; i < 16; i++) {
      audioSmooth.bands[i] += ((audioTarget.bands[i] || 0) - audioSmooth.bands[i]) * 0.34;
    }

    // Track rolling 2.6-second punchiness (bass + transient flux + treble punch)
    const rawPunch = Math.min(1, audioTarget.flux * 1.45 + audioTarget.bass * 0.52 + audioTarget.treble * 0.38);
    fluxHistory.push(rawPunch);
    if (fluxHistory.length > 90) fluxHistory.shift();

    let avgPunch = 0;
    let peakPunch = 0;
    for (const v of fluxHistory) {
      avgPunch += v;
      if (v > peakPunch) peakPunch = v;
    }
    avgPunch = fluxHistory.length ? avgPunch / fluxHistory.length : 0;

    // Slight title hint boost/soften (e.g. "slowed"/"lofi"/"acoustic" leans chill; "rock"/"phonk"/"metal"/"club" leans hype)
    const titleLower = (state.title || '').toLowerCase();
    let genreBias = 0;
    if (/slowed|reverb|lofi|lo-fi|chill|acoustic|piano|ballad/.test(titleLower)) genreBias = -0.16;
    else if (/rock|metal|phonk|hardstyle|club|remix|rage|edm|dubstep/.test(titleLower)) genreBias = 0.18;

    const autoTarget = Math.max(0.08, Math.min(1, avgPunch * 0.72 + peakPunch * 0.38 + genreBias));
    const modeTarget = settings.vibeMode === 'chill' ? 0.16
      : settings.vibeMode === 'groove' ? 0.50
      : settings.vibeMode === 'rock' ? 0.92
      : autoTarget;

    vibeIntensity += (modeTarget - vibeIntensity) * 0.04;

    const tier = getEffectiveVibeTier();
    if (elVibeBadge) {
      const label = tier === 'rock' ? tr('vibeHeavyBadge') : tier === 'groove' ? tr('vibeGrooveBadge') : tr('vibeChillBadge');
      if (elVibeBadge.textContent !== label) {
        elVibeBadge.textContent = label;
        elVibeBadge.classList.toggle('is-heavy', tier === 'rock');
        elVibeBadge.classList.toggle('is-groove', tier === 'groove');
      }
    }
    if (elWpVibeTag) {
      elWpVibeTag.textContent = tier === 'rock' ? 'HEAVY' : tier === 'groove' ? 'GROOVE' : 'CHILL';
    }

    // Drive ONLY the leaf audio-reactive nodes at ~18Hz (55ms) & delta-gated (>0.014)
    // so 144Hz/180Hz displays NEVER thrash backdrop-filter blur caches!
    const modalOpen = !!activePopover || isCoverFlowOpen;
    if (!modalOpen && (now - lastAudioVarMs >= 55) && (Math.abs(audioSmooth.bass - lastAppliedBass) > 0.014 || Math.abs(audioSmooth.energy - lastAppliedPulse) > 0.014)) {
      lastAudioVarMs = now;
      lastAppliedBass = audioSmooth.bass;
      lastAppliedPulse = audioSmooth.energy;
      const bassStr = audioSmooth.bass.toFixed(3);
      const pulseStr = audioSmooth.energy.toFixed(3);
      if (elEdgeAura && settings.showEdgeGlow) {
        elEdgeAura.style.setProperty('--audio-bass', bassStr);
        elEdgeAura.style.setProperty('--audio-pulse', pulseStr);
      }
      if (elClockTime && settings.showClock) {
        elClockTime.style.setProperty('--audio-bass', bassStr);
        elClockTime.style.setProperty('--audio-pulse', pulseStr);
      }
      const activeBg = activeBgSlot === 0 ? elBgA : elBgB;
      if (activeBg && activeBg.classList.contains('is-visible') && !(elVideo && elVideo.classList.contains('is-playing'))) {
        activeBg.style.setProperty('--audio-bass', bassStr);
      }
    }

    // Kinetic Lyric Motion Physics (Active + Previous + Next lines ALL move organically with the beat!)
    if (elLyricShell && state.isPlaying) {
      const t = now * 0.001;
      const hit = Math.max(0, audioSmooth.flux - 0.14);

      if (tier === 'chill') {
        // Gentle water-like vertical breath & subtle swell, ZERO jitter
        const floatY = Math.sin(t * 1.45) * 4.5;
        const floatX = Math.cos(t * 0.85) * 2.0;
        const sc = 1 + audioSmooth.bass * 0.022 + Math.sin(t * 1.45) * 0.008;
        vibeShake.x += (floatX - vibeShake.x) * 0.08;
        vibeShake.y += (floatY - vibeShake.y) * 0.08;
        vibeShake.rot += (Math.sin(t * 0.9) * 0.35 - vibeShake.rot) * 0.08;
        vibeShake.scale += (sc - vibeShake.scale) * 0.12;

        // Phase-offset silky drift for Prev & Next lyrics!
        prevLyricShake.x += (Math.cos(t * 0.85 + 0.8) * 1.8 - prevLyricShake.x) * 0.07;
        prevLyricShake.y += (Math.sin(t * 1.35 + 0.9) * 3.8 - prevLyricShake.y) * 0.07;
        prevLyricShake.scale += ((1 + audioSmooth.bass * 0.015 + Math.sin(t * 1.35 + 0.9) * 0.006) - prevLyricShake.scale) * 0.1;

        nextLyricShake.x += (Math.cos(t * 0.85 - 0.8) * 1.8 - nextLyricShake.x) * 0.07;
        nextLyricShake.y += (Math.sin(t * 1.35 - 0.9) * 3.8 - nextLyricShake.y) * 0.07;
        nextLyricShake.scale += ((1 + audioSmooth.bass * 0.018 + Math.sin(t * 1.35 - 0.9) * 0.006) - nextLyricShake.scale) * 0.1;
      } else if (tier === 'groove') {
        // Rhythmic elastic beat-bounce on bass kicks
        const kickY = -audioSmooth.bass * 6.5 + Math.sin(t * 2.6) * 2.2;
        const kickX = (hit > 0.1 ? (Math.sin(now * 0.09) * hit * 5.5) : Math.cos(t * 1.4) * 1.5);
        const kickRot = Math.sin(now * 0.05) * hit * 1.4;
        const sc = 1 + audioSmooth.bass * 0.055 + hit * 0.045;
        vibeShake.x += (kickX - vibeShake.x) * 0.28;
        vibeShake.y += (kickY - vibeShake.y) * 0.28;
        vibeShake.rot += (kickRot - vibeShake.rot) * 0.25;
        vibeShake.scale += (sc - vibeShake.scale) * 0.32;

        // Secondary elastic wave for Prev & Next lyrics
        prevLyricShake.x += ((kickX * 0.45 + Math.cos(t * 1.6 + 0.7) * 1.6) - prevLyricShake.x) * 0.18;
        prevLyricShake.y += ((-audioSmooth.bass * 4.4 + Math.sin(t * 2.3 + 0.8) * 2.6) - prevLyricShake.y) * 0.18;
        prevLyricShake.scale += ((1 + audioSmooth.bass * 0.028) - prevLyricShake.scale) * 0.22;

        nextLyricShake.x += ((-kickX * 0.45 + Math.cos(t * 1.6 - 0.7) * 1.6) - nextLyricShake.x) * 0.18;
        nextLyricShake.y += ((-audioSmooth.bass * 4.8 + Math.sin(t * 2.3 - 0.8) * 2.6) - nextLyricShake.y) * 0.18;
        nextLyricShake.scale += ((1 + audioSmooth.bass * 0.032) - nextLyricShake.scale) * 0.22;
      } else {
        // Heavy / Rock / Phonk: energetic beat-impact tremor on kicks & snares!
        const impact = Math.min(1, hit * 2.1 + Math.max(0, audioSmooth.bass - 0.35) * 0.9);
        const shakeX = (Math.random() - 0.5) * 14 * impact;
        const shakeY = (Math.random() - 0.5) * 10 * impact - audioSmooth.bass * 5;
        const shakeRot = (Math.random() - 0.5) * 3.4 * impact;
        const sc = 1 + audioSmooth.bass * 0.085 + impact * 0.07;
        vibeShake.x += (shakeX - vibeShake.x) * 0.55;
        vibeShake.y += (shakeY - vibeShake.y) * 0.55;
        vibeShake.rot += (shakeRot - vibeShake.rot) * 0.50;
        vibeShake.scale += (sc - vibeShake.scale) * 0.52;

        // Punchy micro-kick echo on Prev & Next lines
        prevLyricShake.x += (((Math.random() - 0.5) * 6.5 * impact) - prevLyricShake.x) * 0.36;
        prevLyricShake.y += (((Math.random() - 0.5) * 5.0 * impact - audioSmooth.bass * 3.8) - prevLyricShake.y) * 0.36;
        prevLyricShake.scale += ((1 + audioSmooth.bass * 0.045 + impact * 0.03) - prevLyricShake.scale) * 0.38;

        nextLyricShake.x += (((Math.random() - 0.5) * 7.0 * impact) - nextLyricShake.x) * 0.36;
        nextLyricShake.y += (((Math.random() - 0.5) * 5.5 * impact - audioSmooth.bass * 4.2) - nextLyricShake.y) * 0.36;
        nextLyricShake.scale += ((1 + audioSmooth.bass * 0.05 + impact * 0.035) - nextLyricShake.scale) * 0.38;
      }

      elLyricShell.style.transform =
        `translate3d(${vibeShake.x.toFixed(2)}px, ${vibeShake.y.toFixed(2)}px, 0) rotate(${vibeShake.rot.toFixed(2)}deg) scale(${vibeShake.scale.toFixed(4)})`;
      if (elLyricPrev) {
        elLyricPrev.style.transform =
          `translate3d(${prevLyricShake.x.toFixed(2)}px, ${prevLyricShake.y.toFixed(2)}px, 0) scale(${prevLyricShake.scale.toFixed(4)})`;
      }
      if (elLyricNext) {
        elLyricNext.style.transform =
          `translate3d(${nextLyricShake.x.toFixed(2)}px, ${nextLyricShake.y.toFixed(2)}px, 0) scale(${nextLyricShake.scale.toFixed(4)})`;
      }
    } else {
      if (elLyricShell) elLyricShell.style.transform = 'translate3d(0,0,0) scale(1)';
      if (elLyricPrev) elLyricPrev.style.transform = 'translate3d(0,0,0) scale(1)';
      if (elLyricNext) elLyricNext.style.transform = 'translate3d(0,0,0) scale(1)';
    }

    // Dynamic Kinetic Clock Motion (syncs cleanly to Chill / Groove / Rock vibe!)
    if (elClockMotionShell) {
      const t = now * 0.001;
      const hit = Math.max(0, audioSmooth.flux - 0.14);
      if (state.isPlaying) {
        if (tier === 'chill') {
          const cy = Math.sin(t * 1.15 + 1.1) * 3.8;
          const csc = 1 + audioSmooth.bass * 0.024 + Math.sin(t * 1.15) * 0.007;
          clockShake.x += (Math.cos(t * 0.7) * 1.4 - clockShake.x) * 0.08;
          clockShake.y += (cy - clockShake.y) * 0.08;
          clockShake.rot += (Math.sin(t * 0.65) * 0.25 - clockShake.rot) * 0.08;
          clockShake.scale += (csc - clockShake.scale) * 0.12;
        } else if (tier === 'groove') {
          const cy = -audioSmooth.bass * 5.2 + Math.sin(t * 2.2) * 1.8;
          const csc = 1 + audioSmooth.bass * 0.052 + hit * 0.036;
          clockShake.x += (Math.sin(now * 0.06) * hit * 3.0 - clockShake.x) * 0.26;
          clockShake.y += (cy - clockShake.y) * 0.26;
          clockShake.rot += (Math.sin(now * 0.04) * hit * 0.9 - clockShake.rot) * 0.24;
          clockShake.scale += (csc - clockShake.scale) * 0.30;
        } else {
          const impact = Math.min(1, hit * 1.85 + Math.max(0, audioSmooth.bass - 0.35) * 0.8);
          const cx = (Math.random() - 0.5) * 8.5 * impact;
          const cy = (Math.random() - 0.5) * 6.5 * impact - audioSmooth.bass * 4.5;
          const crot = (Math.random() - 0.5) * 2.2 * impact;
          const csc = 1 + audioSmooth.bass * 0.078 + impact * 0.055;
          clockShake.x += (cx - clockShake.x) * 0.50;
          clockShake.y += (cy - clockShake.y) * 0.50;
          clockShake.rot += (crot - clockShake.rot) * 0.45;
          clockShake.scale += (csc - clockShake.scale) * 0.48;
        }
      } else {
        // Gentle calm idle breath even when paused so the clock feels alive
        const cy = Math.sin(t * 0.9) * 2.2;
        clockShake.x += (0 - clockShake.x) * 0.1;
        clockShake.y += (cy - clockShake.y) * 0.08;
        clockShake.rot += (0 - clockShake.rot) * 0.1;
        clockShake.scale += (1 - clockShake.scale) * 0.1;
      }
      elClockMotionShell.style.transform =
        `translate3d(${clockShake.x.toFixed(2)}px, ${clockShake.y.toFixed(2)}px, 0) rotate(${clockShake.rot.toFixed(2)}deg) scale(${clockShake.scale.toFixed(4)})`;
      if (elClockDate) {
        const dy = (Math.sin(t * 0.85 + 0.6) * 2.2 - 2.0).toFixed(2);
        elClockDate.style.transform = `translate3d(0, ${dy}px, 0)`;
      }
    }
    if (elFallbackCoverWrap && !elFallback.hidden && !elFallbackCoverWrap.hidden) {
      const ft = now * 0.001;
      const fy = (Math.sin(ft * 0.95) * 4.0 - 4.0).toFixed(2);
      const fr = (Math.sin(ft * 0.72) * 0.9).toFixed(2);
      const fs = (1 + audioSmooth.bass * 0.06).toFixed(4);
      elFallbackCoverWrap.style.transform = `translate3d(0, ${fy}px, 0) rotate(${fr}deg) scale(${fs})`;
    }

    // Pure GPU transform: scaleY() equalizers at ~20Hz (ZERO 60fps layout reflows inside backdrop-filter glass bars!)
    if (now - lastEqPaintMs >= 48) {
      lastEqPaintMs = now;
      if (brandEqBars.length) {
        const bt = now * 0.006;
        const idxs = [1, 3, 6, 9, 12];
        for (let i = 0; i < brandEqBars.length; i++) {
          const idle = state.isPlaying ? (0.24 + Math.abs(Math.sin(bt + i * 0.9)) * 0.35) : 0.16;
          const v = state.isPlaying ? Math.max(idle * 0.6, audioSmooth.bands[idxs[i]] || 0) : (0.18 + (i === 2 ? 0.32 : i === 1 || i === 3 ? 0.18 : 0));
          brandEqBars[i].style.transform = `scaleY(${(0.22 + v * 0.78).toFixed(3)})`;
        }
      }
      if (dockEqBars.length) {
        const idxs = [1, 4, 8, 12];
        for (let i = 0; i < dockEqBars.length; i++) {
          const v = state.isPlaying ? Math.max(0.14, audioSmooth.bands[idxs[i]] || 0.14) : 0.14;
          dockEqBars[i].style.transform = `scaleY(${(0.18 + v * 0.82).toFixed(3)})`;
        }
      }
      if (wpVisBars.length && IS_WALLPAPER) {
        for (let i = 0; i < wpVisBars.length; i++) {
          const v = state.isPlaying ? Math.max(0.16, audioSmooth.bands[Math.floor(i * 1.5)] || 0.16) : 0.14;
          wpVisBars[i].style.transform = `scaleY(${(0.16 + v * 0.84).toFixed(3)})`;
        }
      }
      if (waveBars.length && !elFallback.hidden) {
        for (let i = 0; i < 16; i++) {
          const v = state.isPlaying ? Math.max(0.14, audioSmooth.bands[i]) : 0.12;
          waveBars[i].style.transform = `scaleY(${(0.16 + v * 0.84).toFixed(3)})`;
        }
      }
    }

    // Re-sync colors when vibe tier shifts in 'vibe' color mode, or ultra-gentle Ambilight video sampling every 14s
    // ONLY when colorTheme actually uses video colors (eliminates periodic GPU->CPU texture readback stutters!).
    const usesVideoColor = settings.colorTheme === 'theme' || settings.colorTheme === 'album' || settings.colorTheme === 'hybrid';
    if (settings.colorTheme === 'vibe' && tier !== lastVibeTierForColor) {
      lastVibeTierForColor = tier;
      updatePaletteTargets(true);
    } else if (usesVideoColor && !IS_WALLPAPER && !videoSampleBlocked && !modalOpen && now >= wheelBusyUntil && now - lastVideoSampleMs > 14000 && elVideo && elVideo.classList.contains('is-playing') && !elVideo.paused) {
      lastVideoSampleMs = now;
      if (sampleVideoFramePalette()) updatePaletteTargets(false);
    }
  }

  function drawFluidAndParticles(now) {
    const t = now * 0.00035;
    for (let i = 0; i < 4; i++) {
      orbColors[i].r += (targetOrbColors[i].r - orbColors[i].r) * 0.035;
      orbColors[i].g += (targetOrbColors[i].g - orbColors[i].g) * 0.035;
      orbColors[i].b += (targetOrbColors[i].b - orbColors[i].b) * 0.035;
    }

    // Skip painting #fluidCanvas completely while full-screen video is actively playing!
    const videoCovering = !!(elVideo && elVideo.classList.contains('is-playing'));
    if (!videoCovering) {
      // Dynamic Fluid base matching live palette (pure obsidian #09090b for monochrome, dark tint for color!)
      const br = Math.max(8, Math.min(20, Math.round(orbColors[0].r * 0.36)));
      const bg = Math.max(8, Math.min(20, Math.round(orbColors[0].g * 0.36)));
      const bb = Math.max(9, Math.min(22, Math.round(orbColors[0].b * 0.36)));
      ctx.fillStyle = `rgb(${br},${bg},${bb})`;
      ctx.fillRect(0, 0, cw, ch);

      const pulseBoost = 1 + audioSmooth.bass * 0.34;
      const blobs = [
        { x: 0.24 + Math.sin(t * 1.1) * 0.16, y: 0.22 + Math.cos(t * 0.8) * 0.14, r: 0.56 * pulseBoost, c: orbColors[1], a: 0.42 + audioSmooth.bass * 0.18 },
        { x: 0.78 + Math.cos(t * 0.9) * 0.15, y: 0.28 + Math.sin(t * 1.2) * 0.16, r: 0.52 * pulseBoost, c: orbColors[2], a: 0.30 + audioSmooth.mid * 0.15 },
        { x: 0.52 + Math.sin(t * 0.7 + 2) * 0.2, y: 0.82 + Math.cos(t * 1.0) * 0.12, r: 0.60 * pulseBoost, c: orbColors[0], a: 0.46 },
        { x: 0.16 + Math.cos(t * 0.6 + 1) * 0.12, y: 0.76 + Math.sin(t * 0.9) * 0.14, r: 0.48, c: orbColors[3], a: 0.36 }
      ];

      ctx.globalCompositeOperation = 'screen';
      const maxDim = Math.max(cw, ch);
      for (const b of blobs) {
        const gx = b.x * cw;
        const gy = b.y * ch;
        const gr = b.r * maxDim;
        const grad = ctx.createRadialGradient(gx, gy, 0, gx, gy, gr);
        grad.addColorStop(0, `rgba(${b.c.r | 0},${b.c.g | 0},${b.c.b | 0},${b.a.toFixed(3)})`);
        grad.addColorStop(1, 'rgba(0,0,0,0)');
        ctx.fillStyle = grad;
        ctx.fillRect(0, 0, cw, ch);
      }
      ctx.globalCompositeOperation = 'source-over';
    }

    // Pre-rendered glowing bokeh sprite (rebuilt ONLY when palette hue shifts -> ZERO gradient GC allocs per frame!)
    const pc = orbColors[2];
    const spriteKey = `${(pc.r >> 2)},${(pc.g >> 2)},${(pc.b >> 2)}`;
    if (spriteKey !== lastSpriteColorKey) {
      lastSpriteColorKey = spriteKey;
      spriteCtx.clearRect(0, 0, 48, 48);
      const sg = spriteCtx.createRadialGradient(24, 24, 0, 24, 24, 24);
      sg.addColorStop(0, 'rgba(255,255,255,1)');
      sg.addColorStop(0.42, `rgba(${pc.r | 0},${pc.g | 0},${pc.b | 0},0.55)`);
      sg.addColorStop(1, 'rgba(0,0,0,0)');
      spriteCtx.fillStyle = sg;
      spriteCtx.fillRect(0, 0, 48, 48);
    }

    pCtx.clearRect(0, 0, pw, ph);
    const speedMult = 0.7 + vibeIntensity * 1.8 + audioSmooth.bass * 1.6;
    for (const pt of particles) {
      pt.y -= pt.vy * speedMult;
      pt.x += pt.vx * speedMult + Math.sin(now * 0.0007 + pt.phase) * 0.00018;
      if (pt.y < -0.05) { pt.y = 1.05; pt.x = Math.random(); }
      if (pt.x < -0.05) pt.x = 1.05;
      if (pt.x > 1.05) pt.x = -0.05;

      const rad = pt.r * (1 + audioSmooth.bass * 0.55) * 3.4;
      const a = Math.min(0.85, pt.alpha * (0.65 + audioSmooth.energy * 0.9));
      pCtx.globalAlpha = a;
      pCtx.drawImage(particleSprite, pt.x * pw - rad, pt.y * ph - rad, rad * 2, rad * 2);
    }
    pCtx.globalAlpha = 1;
  }

  // =========================================================
  // 3. CLOCK + KARAOKE WORD-BY-WORD PROGRESSIVE GLOW LYRICS
  // =========================================================
  function formatTime(ms) {
    const s = Math.max(0, Math.floor((ms || 0) / 1000));
    const m = Math.floor(s / 60);
    const r = s % 60;
    return `${m}:${r < 10 ? '0' : ''}${r}`;
  }

  function updateClock() {
    const d = new Date();
    const days = ['Sun', 'Mon', 'Tue', 'Wed', 'Thu', 'Fri', 'Sat'];
    const months = ['Jan', 'Feb', 'Mar', 'Apr', 'May', 'Jun', 'Jul', 'Aug', 'Sep', 'Oct', 'Nov', 'Dec'];
    elClockDate.textContent = `${days[d.getDay()]} ${months[d.getMonth()]} ${d.getDate()}`;
    let h = d.getHours();
    if (!settings.clock24Hour) {
      h = h % 12;
      if (h === 0) h = 12;
    }
    const timeStr = `${h}:${String(d.getMinutes()).padStart(2, '0')}`;
    if (timeStr === lastClockStr && elClockTime.children.length > 0) return;

    const prevStr = lastClockStr;
    lastClockStr = timeStr;
    elClockTime.innerHTML = '';

    for (let i = 0; i < timeStr.length; i++) {
      const ch = timeStr[i];
      const sp = document.createElement('span');
      if (ch === ':') {
        sp.className = 'clk-colon';
        sp.textContent = ':';
      } else {
        const changed = prevStr.length === timeStr.length ? prevStr[i] !== ch : !!prevStr;
        sp.className = 'clk-digit' + (changed ? ' is-flipping' : '');
        sp.textContent = ch;
      }
      elClockTime.appendChild(sp);
    }
  }
  updateClock();
  setInterval(updateClock, 1000);

  function showHudToast(text) {
    if (!elHudToast || IS_WALLPAPER) return;
    elHudToast.textContent = text;
    elHudToast.classList.add('is-visible');
    clearTimeout(hudToastTimer);
    hudToastTimer = setTimeout(() => elHudToast.classList.remove('is-visible'), 1750);
  }

  function syncPlaybackClock(posMs, updatedAtMs, isPlaying, forceSnap) {
    const nowPerf = performance.now();
    // Local WebView2 IPC takes <5ms; tightly clamp transit [0..45ms] so clock NEVER overshoots ahead of audio!
    const transit = (isPlaying && updatedAtMs) ? Math.max(0, Math.min(45, Date.now() - updatedAtMs)) : 0;
    const incoming = Math.max(0, (posMs || 0) + transit);

    if (forceSnap || clockIsPlaying !== !!isPlaying) {
      clockAnchorPosMs = incoming;
      clockAnchorPerfMs = nowPerf;
      clockIsPlaying = !!isPlaying;
      return;
    }

    const currentEst = getEstimatedPosMs();
    const diff = incoming - currentEst;
    if (Math.abs(diff) > 160) {
      // Genuine seek or track jump -> snap immediately
      clockAnchorPosMs = incoming;
      clockAnchorPerfMs = nowPerf;
    } else if (Math.abs(diff) > 12) {
      // Ultra-tight 1:1 PLL lock within ±12ms of Spotify audio clock!
      clockAnchorPosMs = currentEst + diff * 0.45;
      clockAnchorPerfMs = nowPerf;
    }
  }

  function getEstimatedPosMs() {
    let pos = clockAnchorPosMs;
    if (clockIsPlaying) {
      pos += Math.max(0, performance.now() - clockAnchorPerfMs);
    }
    if (state.durationMs > 0 && pos > state.durationMs) pos = state.durationMs;
    return pos;
  }

  let activeLyricRenderMode = 'true-word'; // 'true-word' | 'line-glow' | 'vocal-word'
  let lastRenderedLyricText = '';

  function getCurrentTrackOffsetMs() {
    const tk = state.trackKey;
    if (tk && settings.trackOffsets && typeof settings.trackOffsets[tk] === 'number') {
      return settings.trackOffsets[tk];
    }
    return typeof settings.lyricOffsetMs === 'number' ? settings.lyricOffsetMs : 0;
  }

  function setCurrentTrackOffsetMs(nextOff) {
    const clamped = Math.max(-4000, Math.min(4000, Math.round(nextOff)));
    const tk = state.trackKey || '';
    if (!settings.trackOffsets || typeof settings.trackOffsets !== 'object') settings.trackOffsets = {};
    if (tk) {
      if (clamped === 0) delete settings.trackOffsets[tk];
      else settings.trackOffsets[tk] = clamped;
    } else {
      settings.lyricOffsetMs = clamped;
    }
    updateOffsetLabel();
    lastLyricIdx = -2;
    tickPlaybackAndLyrics();
    post({ type: 'setTrackOffset', trackKey: tk, offsetMs: clamped });
  }

  function updateLyricModeBadge() {
    const badge = $('lyricModeBadge');
    if (!badge) return;
    const style = settings.lyricStyle || 'auto';
    const isWord = !!state.wordSynced && style !== 'line';
    const src = (state.lyricsSource || '').toLowerCase();
    if (isWord) {
      if (src === 'ttml') badge.textContent = 'TTML Sing';
      else if (src === 'krc') badge.textContent = 'KRC Word';
      else if (src === 'yrc') badge.textContent = 'YRC Word';
      else badge.textContent = tr('wordSyncTag');
    } else if (style === 'line') {
      badge.textContent = tr('lsLine');
    } else {
      badge.textContent = tr('lsVocal');
    }
    badge.classList.toggle('is-word', isWord);
  }

  // Render REAL Apple Music TTML / NetEase YRC millisecond-accurate word/syllable spans!
  function buildTrueWordSpans(words) {
    elLyricCurrent.innerHTML = '';
    activeWordMeta = [];
    if (!Array.isArray(words) || !words.length) return;

    const frag = document.createDocumentFragment();
    let i = 0;
    while (i < words.length) {
      // Group contiguous syllables without spaceAfter (e.g. TTML "under"+"stand") inside one nowrap .lw-group!
      if (words[i].spaceAfter === false && i + 1 < words.length) {
        const grp = document.createElement('span');
        grp.className = 'lw-group';
        while (i < words.length) {
          const w = words[i];
          const sp = document.createElement('span');
          sp.className = 'lw';
          sp.textContent = w.text;
          sp.style.setProperty('--wp', '0%');
          grp.appendChild(sp);
          activeWordMeta.push({
            el: sp,
            startMs: w.startMs,
            endMs: Math.max(w.startMs + 45, w.endMs),
            lastMode: 0,
            lastWp: '0%'
          });
          i++;
          if (w.spaceAfter !== false) break;
        }
        frag.appendChild(grp);
      } else {
        const w = words[i];
        const sp = document.createElement('span');
        sp.className = 'lw';
        sp.textContent = w.text;
        sp.style.setProperty('--wp', '0%');
        frag.appendChild(sp);
        activeWordMeta.push({
          el: sp,
          startMs: w.startMs,
          endMs: Math.max(w.startMs + 45, w.endMs),
          lastMode: 0,
          lastWp: '0%'
        });
        i++;
      }
    }
    elLyricCurrent.appendChild(frag);
  }

  // Render Apple Music / Spotify Whole-Line Liquid Glow (0% fake word splitting, 100% never out-of-sync, ultra-fast!)
  function renderWholeLineGlow(lineText) {
    const clean = (lineText || '').trim();
    elLyricCurrent.innerHTML = '';
    activeWordMeta = [];
    const sp = document.createElement('span');
    sp.className = 'lyric-line-whole';
    sp.textContent = clean || '♪  ♪  ♪';
    elLyricCurrent.appendChild(sp);
  }

  // 1:1 Time-Locked Syllable-Weighted Word Pacing (fallback ONLY for Line-LRC tracks lacking real TTML/KRC/YRC words!)
  // Zero volume-dependent speed drift, zero sudden leash jumps — locked strictly 1:1 to Spotify audio clock!
  function buildVocalWordSpans(lineText, startMs, endMs, hasExplicitEnd) {
    const clean = (lineText || '').trim();
    elLyricCurrent.innerHTML = '';
    activeWordMeta = [];
    if (!clean) {
      renderWholeLineGlow('');
      return;
    }

    const words = clean.split(/\s+/);
    const weights = words.map((w) => {
      const core = w.replace(/[^\p{L}\p{N}]/gu, '');
      const vowelGroups = (core.match(/[aeiouyàáạảãâầấậẩẫăằắặẳẵèéẹẻẽêềếệểễìíịỉĩòóọỏõôồốộổỗơờớợởỡùúụủũưừứựửữỳýỵỷỹ]+/gi) || []).length;
      return Math.max(1.4, vowelGroups * 1.35 + core.length * 0.36) + (/[,;:.?!…)\]]$/.test(w) ? 1.35 : 0);
    });
    const totalW = weights.reduce((a, b) => a + b, 0);
    const gapDur = Math.max(600, endMs - startMs);
    const naturalCap = Math.min(7200, Math.max(1200, words.length * 390 + clean.length * 38));
    const totalDur = hasExplicitEnd
      ? Math.max(500, gapDur * 0.96)
      : Math.min(Math.max(500, gapDur * 0.88), naturalCap);

    let cursorMs = startMs;
    const frag = document.createDocumentFragment();
    words.forEach((word, i) => {
      const wDur = (weights[i] / totalW) * totalDur;
      const sp = document.createElement('span');
      sp.className = 'lw';
      sp.textContent = word;
      sp.style.setProperty('--wp', '0%');
      frag.appendChild(sp);
      activeWordMeta.push({
        el: sp,
        startMs: cursorMs,
        endMs: cursorMs + wDur,
        lastMode: 0,
        lastWp: '0%'
      });
      cursorMs += wDur;
    });
    elLyricCurrent.appendChild(frag);
  }

  function updateKaraokeWords(nowPosMs) {
    for (let i = 0; i < activeWordMeta.length; i++) {
      const m = activeWordMeta[i];
      if (nowPosMs >= m.endMs) {
        if (m.lastMode !== 2) {
          m.lastMode = 2;
          m.lastWp = '100%';
          m.el.style.setProperty('--wp', '100%');
          m.el.classList.add('is-sung');
          m.el.classList.remove('is-singing');
        }
      } else if (nowPosMs >= m.startMs) {
        const p = Math.max(0, Math.min(1, (nowPosMs - m.startMs) / Math.max(40, m.endMs - m.startMs)));
        const wp = Math.min(100, Math.round(p * 34) * 3) + '%';
        if (wp !== m.lastWp) {
          m.lastWp = wp;
          m.el.style.setProperty('--wp', wp);
        }
        if (m.lastMode !== 1) {
          m.lastMode = 1;
          m.el.classList.add('is-singing');
          m.el.classList.remove('is-sung');
        }
      } else if (m.lastMode !== 0) {
        m.lastMode = 0;
        m.lastWp = '0%';
        m.el.style.setProperty('--wp', '0%');
        m.el.classList.remove('is-sung', 'is-singing');
      }
    }
  }

  function rebuildEffectiveLyricLines() {
    // STRICTLY ONLY use REAL timestamped synced lyrics for karaoke! NEVER fake-time plain lyrics!
    if (state.lyricsStatus === 'synced' && state.lyrics && state.lyrics.length > 0) {
      effectiveLyricLines = state.lyrics;
      return;
    }
    effectiveLyricLines = [];
  }

  function renderSyncedLyricAt(idx, posMs) {
    const lines = effectiveLyricLines;
    if (!lines.length) return;

    elFallback.hidden = true;
    if (elPlainLyricsCard) elPlainLyricsCard.hidden = true;
    elLyricPrev.hidden = false;
    elLyricShell.hidden = false;
    elLyricNext.hidden = false;

    // Batch ALL animation class removals & DOM content writes first -> ONE single layout flush instead of 4!
    const oldText = (lastRenderedLyricText || '').trim();
    const hasGhost = !!(oldText && oldText !== '♪  ♪  ♪');
    if (hasGhost) {
      elLyricGhost.textContent = oldText;
      elLyricGhost.classList.remove('is-leaving');
    }

    const prevLine = idx > 0 ? lines[idx - 1] : null;
    const currLine = idx >= 0 ? lines[idx] : { text: state.title || '♪', timeMs: 0 };
    const nextLine = idx + 1 < lines.length ? lines[idx + 1] : null;
    lastRenderedLyricText = (currLine.text || '').trim();

    elLyricPrev.textContent = prevLine ? (prevLine.text || '♪') : '';
    elLyricPrev.dataset.seek = prevLine ? prevLine.timeMs : '';
    elLyricPrev.classList.remove('is-shifting');

    const startMs = currLine.timeMs || 0;
    const hasExplicitEnd = currLine.endMs > startMs;
    const endMs = hasExplicitEnd
      ? currLine.endMs
      : (nextLine ? nextLine.timeMs : Math.max(startMs + 3600, state.durationMs || startMs + 3600));

    elLyricCurrent.classList.remove('is-interlude', 'enter-chill', 'enter-groove', 'enter-rock');

    // APPLE MUSIC SING 1:1 ENGINE:
    // 0. Instrumental intro before first lyric line (idx < 0) -> calm glowing track title, NEVER fake word-sweep!
    // 1. Real TTML / YRC / KRC / Enhanced-LRC word timestamps -> exact millisecond syllable illumination!
    // 2. Line-LRC fallback -> strict 1:1 time-locked syllable-weighted word glow (zero volume drift/jumps!)
    // 3. Explicit 'line' style in Studio -> whole-line liquid glow!
    const hasTrueWords = idx >= 0 && Array.isArray(currLine.words) && currLine.words.length > 0;
    const style = settings.lyricStyle || 'auto';
    if (idx < 0 || style === 'line') {
      activeLyricRenderMode = 'line-glow';
      renderWholeLineGlow(currLine.text);
    } else if (hasTrueWords && style !== 'vocal') {
      activeLyricRenderMode = 'true-word';
      buildTrueWordSpans(currLine.words);
    } else {
      activeLyricRenderMode = 'vocal-word';
      buildVocalWordSpans(currLine.text, startMs, endMs, hasExplicitEnd);
    }

    elLyricNext.textContent = nextLine ? (nextLine.text || '') : '';
    elLyricNext.dataset.seek = nextLine ? nextLine.timeMs : '';
    elLyricNext.classList.remove('is-shifting');

    // Single batched layout flush for all lyric transition keyframes
    void elLyricShell.offsetWidth;

    const tier = getEffectiveVibeTier();
    if (hasGhost) elLyricGhost.classList.add('is-leaving');
    if (prevLine) elLyricPrev.classList.add('is-shifting');
    elLyricCurrent.classList.add('enter-' + tier);
    if (nextLine) elLyricNext.classList.add('is-shifting');

    if (activeLyricRenderMode === 'true-word' || activeLyricRenderMode === 'vocal-word') {
      updateKaraokeWords(posMs);
    }
  }

  function tickPlaybackAndLyrics() {
    const pos = getEstimatedPosMs();
    const dur = state.durationMs || 0;
    const ratio = dur > 0 ? Math.max(0, Math.min(1, pos / dur)) : 0;

    if (!IS_WALLPAPER) {
      const timeStr = `${formatTime(pos)} / ${formatTime(dur)}`;
      if (timeStr !== lastDockTimeStr) {
        lastDockTimeStr = timeStr;
        elDockTime.textContent = timeStr;
      }
      if (Math.abs(ratio - lastDockProgRatio) >= 0.0008) {
        lastDockProgRatio = ratio;
        elDockProgressFill.style.transform = `scaleX(${ratio.toFixed(4)})`;
      }
    } else if (elWpProgressFill && Math.abs(ratio - lastWpProgRatio) >= 0.0008) {
      lastWpProgRatio = ratio;
      elWpProgressFill.style.transform = `scaleX(${ratio.toFixed(4)})`;
    }

    if (effectiveLyricLines.length > 0 && settings.showLyrics) {
      const userOffset = getCurrentTrackOffsetMs();
      // Vocal-anticipation lead:
      // - Word-synced (TTML/KRC/YRC, Spotify-phase-locked): +75ms lead so word #1 begins illuminating a few tens of ms
      //   right BEFORE the singer starts singing, then remaining words track 1:1 with the vocal!
      // - Line-only LRC (Spotify/LRCLIB cadence): +20ms so lines open in tight lockstep with Spotify!
      const vocalLeadMs = state.wordSynced ? 75 : 20;
      const effectivePos = Math.max(0, pos + userOffset + vocalLeadMs);

      // Find active line; pre-cue incoming line smoothly before word #1 illuminates (160ms after finished line, 55ms back-to-back)
      let idx = -1;
      for (let i = 0; i < effectiveLyricLines.length; i++) {
        if (effectiveLyricLines[i].timeMs <= effectivePos) idx = i;
        else break;
      }
      if (idx + 1 < effectiveLyricLines.length) {
        const nextLn = effectiveLyricLines[idx + 1];
        const prevEnd = idx >= 0 ? (effectiveLyricLines[idx].endMs || 0) : 0;
        const prevFinished = idx < 0 || (prevEnd > 0 && prevEnd <= effectivePos) || (nextLn.timeMs - effectiveLyricLines[idx].timeMs > 2200);
        const preCueMs = prevFinished ? 160 : 55;
        if (nextLn.timeMs <= effectivePos + preCueMs) {
          idx = idx + 1;
        }
      }

      if (idx !== lastLyricIdx) {
        lastLyricIdx = idx;
        lastWordPaintMs = performance.now();
        renderSyncedLyricAt(idx, effectivePos);
      } else if (activeLyricRenderMode === 'true-word' || activeLyricRenderMode === 'vocal-word') {
        const nowWord = performance.now();
        if (nowWord - lastWordPaintMs >= 36) {
          lastWordPaintMs = nowWord;
          updateKaraokeWords(effectivePos);
        }
      }

      // Softly dim finished line during long instrumental interludes (>2.4s past endMs with >3s until next verse)
      if (idx >= 0) {
        const curLn = effectiveLyricLines[idx];
        const nxtLn = idx + 1 < effectiveLyricLines.length ? effectiveLyricLines[idx + 1] : null;
        const isInterlude = curLn.endMs > curLn.timeMs
          && effectivePos > curLn.endMs + 2400
          && (!nxtLn || nxtLn.timeMs - effectivePos > 3000);
        elLyricCurrent.classList.toggle('is-interlude', isInterlude);
      }
    }
  }

  function renderCenterStageContent() {
    if (!settings.showLyrics) return;
    rebuildEffectiveLyricLines();
    if (effectiveLyricLines.length > 0) {
      elFallback.hidden = true;
      if (elPlainLyricsCard) elPlainLyricsCard.hidden = true;
      elLyricPrev.hidden = false;
      elLyricShell.hidden = false;
      elLyricNext.hidden = false;
      lastLyricIdx = -2;
      tickPlaybackAndLyrics();
    } else if (state.lyricsStatus === 'plain' && state.plainLyrics && state.plainLyrics.trim() && !IS_WALLPAPER && elPlainLyricsCard) {
      // Honest frosted scrollable static lyrics sheet (NEVER pretends to be synced!)
      elLyricPrev.hidden = true;
      elLyricShell.hidden = true;
      elLyricNext.hidden = true;
      elFallback.hidden = true;
      elPlainLyricsCard.hidden = false;
      elPlainLyricsTitle.textContent = state.title || 'Lyrics';
      elPlainLyricsBadge.textContent = tr('unsyncedBadge');
      elPlainLyricsBody.textContent = state.plainLyrics.trim();
      elPlainLyricsBody.scrollTop = 0;
    } else {
      elLyricPrev.hidden = true;
      elLyricShell.hidden = true;
      elLyricNext.hidden = true;
      if (elPlainLyricsCard) elPlainLyricsCard.hidden = true;
      elFallback.hidden = false;

      if (state.connected && state.title) {
        elFallbackCoverWrap.hidden = false;
        elFallbackCover.src = state.artworkUrl || FALLBACK_ART;
        elFallbackTitle.textContent = state.title;
        elFallbackArtist.textContent = state.artist || state.album || 'Spotify';
        elLaunchSpotifyBtn.hidden = true;
        if (elFallbackLyricBadge) {
          const badgeSig = `${state.trackKey || ''}|${state.lyricsStatus || 'none'}`;
          const nextText = state.lyricsStatus === 'instrumental'
            ? tr('instrumental')
            : state.lyricsStatus === 'loading'
              ? tr('loadingLyrics')
              : tr('noLyrics');
          elFallbackLyricBadge.textContent = nextText;

          if (badgeSig !== lastFallbackBadgeSig) {
            lastFallbackBadgeSig = badgeSig;
            clearTimeout(fallbackBadgeFadeTimer);
            clearTimeout(fallbackBadgeHideTimer);
            elFallbackLyricBadge.hidden = false;
            elFallbackLyricBadge.classList.remove('is-fading-out');

            // Auto-hide "Lyric Not Found" / "Instrumental" smoothly after 4 seconds!
            if (state.lyricsStatus !== 'loading') {
              fallbackBadgeFadeTimer = setTimeout(() => {
                elFallbackLyricBadge.classList.add('is-fading-out');
                fallbackBadgeHideTimer = setTimeout(() => {
                  elFallbackLyricBadge.hidden = true;
                }, 650);
              }, 4000);
            }
          }
        }
      } else {
        elFallbackCoverWrap.hidden = true;
        elFallbackTitle.textContent = state.spotifyRunning ? tr('spotifyPaused') : tr('spotifyConnect');
        elFallbackArtist.textContent = 'Spotify';
        elLaunchSpotifyBtn.hidden = IS_WALLPAPER;
        if (elFallbackLyricBadge) {
          clearTimeout(fallbackBadgeFadeTimer);
          clearTimeout(fallbackBadgeHideTimer);
          lastFallbackBadgeSig = '';
          elFallbackLyricBadge.hidden = true;
          elFallbackLyricBadge.classList.remove('is-fading-out');
        }
      }
    }
  }

  // =========================================================
  // 4. PURE-GPU VIRTUAL TRANSFORM WHEEL (ZERO scrollTop, ZERO BOUNCE, 120FPS!)
  // =========================================================
  function updateQueueWheelPadding() {
    if (IS_WALLPAPER || !elQueueWheelWrap) return;
    const h = elQueueWheelWrap.clientHeight;
    if (h > 60) wheelViewportH = h;
    renderWheelPositions();
  }

  if (!IS_WALLPAPER && elQueueWheelWrap && typeof ResizeObserver !== 'undefined') {
    new ResizeObserver(() => updateQueueWheelPadding()).observe(elQueueWheelWrap);
  }

  function renderWheelPositions() {
    if (IS_WALLPAPER || !elQueueList || elQueuePanel.classList.contains('is-collapsed')) return;
    const rows = elQueueList.children;
    const len = rows.length;
    if (!len) return;

    const centerTop = (wheelViewportH - QUEUE_ROW_H) * 0.5;
    const pos = wheelPosFloat;
    const closestIdx = Math.max(0, Math.min(len - 1, Math.round(pos)));

    for (let i = 0; i < len; i++) {
      const row = rows[i];
      const offset = i - pos;
      const abs = Math.abs(offset);

      if (abs > 3.6) {
        if (row.style.visibility !== 'hidden') {
          row.style.visibility = 'hidden';
          row.style.opacity = '0';
          row.style.pointerEvents = 'none';
          if (row.classList.contains('is-focused')) row.classList.remove('is-focused');
        }
        continue;
      }

      const focusFactor = Math.exp(-(abs * abs) * 1.55);
      const scale = 0.82 + focusFactor * 0.22; // 1.04 at center (64.5px inside 66px lens), 0.82 away -> zero overlap!
      const tx = (1 - focusFactor) * -4.5;
      const y = centerTop + offset * QUEUE_ROW_H;
      const opacity = Math.max(0.18, 0.32 + focusFactor * 0.68);

      row.style.transform = `translate3d(${tx.toFixed(1)}px, ${y.toFixed(2)}px, 0) scale(${scale.toFixed(3)})`;
      row.style.opacity = opacity.toFixed(3);
      row.style.zIndex = String(10 - Math.min(9, Math.round(abs)));
      if (row.style.visibility !== 'visible') {
        row.style.visibility = 'visible';
        row.style.pointerEvents = 'auto';
      }

      const wantFocused = abs < 0.45;
      if (row.classList.contains('is-focused') !== wantFocused) {
        row.classList.toggle('is-focused', wantFocused);
      }
    }

    wheelFocusedIndex = closestIdx;
  }

  // Alias kept for resize / settings toggle call sites
  function updateQueueWheelTransforms() {
    renderWheelPositions();
  }

  function setWheelInstant(idx) {
    if (IS_WALLPAPER || !elQueueList) return;
    const maxIdx = Math.max(0, elQueueList.children.length - 1);
    const clamped = Math.max(0, Math.min(maxIdx, idx));
    wheelTargetIdx = clamped;
    wheelPosFloat = clamped;
    wheelFocusedIndex = clamped;
    wheelAnimating = false;
    renderWheelPositions();
  }

  function stepWheelSpring(ts) {
    if (!wheelAnimating || wheelDragActive || IS_WALLPAPER || !elQueueList) {
      wheelAnimating = false;
      return;
    }
    const dt = wheelLastAnimTs ? Math.min(0.05, Math.max(0.004, (ts - wheelLastAnimTs) * 0.001)) : 0.016;
    wheelLastAnimTs = ts;

    // Frame-rate-independent critically-damped spring (identical silky feel on 60Hz/120Hz/144Hz/240Hz!)
    const factor = 1 - Math.exp(-16 * dt);
    const diff = wheelTargetIdx - wheelPosFloat;
    if (Math.abs(diff) < 0.002) {
      wheelPosFloat = wheelTargetIdx;
      wheelAnimating = false;
    } else {
      wheelPosFloat += diff * factor;
    }

    renderWheelPositions();

    if (wheelAnimating) {
      requestAnimationFrame(stepWheelSpring);
    }
  }

  function animateWheelTo(idx) {
    if (IS_WALLPAPER || !elQueueList || !elQueueList.children.length) return;
    const maxIdx = elQueueList.children.length - 1;
    wheelTargetIdx = Math.max(0, Math.min(maxIdx, Math.round(idx)));
    wheelBusyUntil = performance.now() + 280;
    if (!wheelAnimating) {
      wheelAnimating = true;
      wheelLastAnimTs = 0;
      requestAnimationFrame(stepWheelSpring);
    }
  }

  // Zero-drop Mouse Wheel + Precision Touchpad listener on the ENTIRE wheel viewport!
  elQueueWheelWrap?.addEventListener('wheel', (e) => {
    e.preventDefault();
    e.stopPropagation();
    const len = elQueueList?.children.length || 0;
    if (!len) return;

    lastWheelInteractionAt = Date.now();
    const rawDy = e.deltaMode === 1 ? e.deltaY * 32 : e.deltaMode === 2 ? e.deltaY * 160 : e.deltaY;
    if (!rawDy) return;

    // Discrete mouse wheel notch vs fine laptop touchpad scroll
    if (e.deltaMode !== 0 || Math.abs(rawDy) >= 38) {
      wheelTouchpadAcc = 0;
      const steps = Math.sign(rawDy) * Math.min(3, Math.max(1, Math.round(Math.abs(rawDy) / 110)));
      animateWheelTo(wheelTargetIdx + steps);
    } else {
      wheelTouchpadAcc += rawDy;
      clearTimeout(wheelTouchpadResetTimer);
      wheelTouchpadResetTimer = setTimeout(() => { wheelTouchpadAcc = 0; }, 140);
      if (Math.abs(wheelTouchpadAcc) >= 36) {
        const dir = Math.sign(wheelTouchpadAcc);
        wheelTouchpadAcc -= dir * 36;
        animateWheelTo(wheelTargetIdx + dir);
      }
    }
  }, { passive: false });

  // Silky Click-and-Drag Spin Support (1:1 finger/cursor tracking + rubber-band + momentum snap!)
  elQueueWheelWrap?.addEventListener('pointerdown', (e) => {
    if (e.button !== 0 || !elQueueList?.children.length) return;
    wheelDragActive = true;
    wheelDragMoved = false;
    wheelAnimating = false;
    wheelDragStartY = e.clientY;
    wheelDragLastY = e.clientY;
    wheelDragLastTs = performance.now();
    wheelDragVelocity = 0;
    wheelDragStartPos = wheelPosFloat;
    lastWheelInteractionAt = Date.now();
  });

  window.addEventListener('pointermove', (e) => {
    if (!wheelDragActive) return;
    const dyTotal = e.clientY - wheelDragStartY;
    if (!wheelDragMoved && Math.abs(dyTotal) > 6) {
      wheelDragMoved = true;
      elQueueWheelWrap?.classList.add('is-dragging');
    }
    if (!wheelDragMoved) return;

    const now = performance.now();
    const dt = Math.max(4, now - wheelDragLastTs);
    wheelDragVelocity = (e.clientY - wheelDragLastY) / dt; // px per ms
    wheelDragLastY = e.clientY;
    wheelDragLastTs = now;
    wheelBusyUntil = now + 260;
    lastWheelInteractionAt = Date.now();

    const maxIdx = Math.max(0, (elQueueList?.children.length || 1) - 1);
    let nextPos = wheelDragStartPos - dyTotal / QUEUE_ROW_H;
    // Gentle Apple-style rubber band at edges
    if (nextPos < 0) nextPos *= 0.28;
    else if (nextPos > maxIdx) nextPos = maxIdx + (nextPos - maxIdx) * 0.28;

    wheelPosFloat = nextPos;
    renderWheelPositions();
  }, { passive: true });

  const finishWheelDrag = () => {
    if (!wheelDragActive) return;
    wheelDragActive = false;
    elQueueWheelWrap?.classList.remove('is-dragging');
    if (wheelDragMoved) {
      const momentumRows = -(wheelDragVelocity * 150) / QUEUE_ROW_H;
      animateWheelTo(Math.round(wheelPosFloat + Math.max(-3, Math.min(3, momentumRows))));
      setTimeout(() => { wheelDragMoved = false; }, 40);
    }
  };
  window.addEventListener('pointerup', finishWheelDrag, { passive: true });
  window.addEventListener('pointercancel', finishWheelDrag, { passive: true });

  // Main silky animation loop: true 0Hz sleep when hidden or Wallpaper-throttled,
  // VSync-aligned paced scheduling (eliminates 180Hz/240Hz empty BeginMainFrame IPC wakes!),
  // and 0 canvas uploads while 1080p video plays!
  function scheduleNextFrame(delayMs) {
    if (rafId || rafTimerId || document.hidden || (IS_WALLPAPER && wallpaperThrottled)) return;
    if (delayMs > 0) {
      rafTimerId = setTimeout(() => {
        rafTimerId = 0;
        if (!document.hidden && !(IS_WALLPAPER && wallpaperThrottled)) {
          rafId = requestAnimationFrame(frame);
        }
      }, delayMs);
    } else {
      rafId = requestAnimationFrame(frame);
    }
  }

  function ensureRafRunning() {
    if (!rafId && !rafTimerId && !document.hidden && !(IS_WALLPAPER && wallpaperThrottled)) {
      rafId = requestAnimationFrame(frame);
    }
  }

  function frame(now) {
    rafId = 0;
    if (document.hidden || (IS_WALLPAPER && wallpaperThrottled)) return;

    const modalOpen = !!activePopover || isCoverFlowOpen;
    const videoPlaying = !!(elVideo && elVideo.classList.contains('is-playing'));
    if (!modalOpen) {
      updateVibePhysics(now);
      // Zero CPU->GPU canvas uploads fighting hardware 1080p video playback!
      if (!videoPlaying) {
        const wheelSpinning = now < wheelBusyUntil;
        const canvasMinInterval = wheelSpinning ? 140 : (state.isPlaying ? 75 : 280);
        if (now - lastCanvasPaint >= canvasMinInterval) {
          lastCanvasPaint = now;
          drawFluidAndParticles(now);
        }
      }
    }
    tickPlaybackAndLyrics();

    // True VSync-aligned pacing: ~42fps playing, ~30fps over 1080p video (gives video decoder 100% GPU priority!), ~12fps paused
    const idlePaused = !state.isPlaying && audioSmooth.energy < 0.01 && audioSmooth.bass < 0.01;
    const nextDelay = idlePaused ? 78 : (videoPlaying ? 28 : 18);
    scheduleNextFrame(nextDelay);
  }
  ensureRafRunning();

  // =========================================================
  // 5. BACKDROP MEDIA ENGINE (Off-UI-Thread Loopback HTTP/1.1 206 + Freeze Watchdog)
  // =========================================================
  function isLocalAuraMediaUrl(url) {
    return typeof url === 'string' && (
      url.startsWith('http://127.0.0.1:') ||
      url.includes('media.auraplay.local') ||
      url.includes('cache.auraplay.local')
    );
  }

  function setVideoPlayingState(active) {
    elVideo.classList.toggle('is-playing', !!active);
    document.body.classList.toggle('has-video-playing', !!active);
  }

  function clearBackdropVideo() {
    currentVideoSrc = '';
    desiredVideoSrc = '';
    videoPalette = null;
    videoSampleBlocked = false;
    videoLastTime = -1;
    videoLastProgressAt = 0;
    videoStallRetries = 0;
    setVideoPlayingState(false);
    elVideo.pause();
    elVideo.removeAttribute('src');
    elVideo.removeAttribute('crossorigin');
    elVideo.load();
    updatePaletteTargets(true);
  }

  function activateVideoSource(url) {
    if (!url) {
      clearBackdropVideo();
      return;
    }
    if (IS_WALLPAPER && wallpaperThrottled) {
      // Do NOT allocate a second hardware video decoder while Stage visibly covers Desktop Wallpaper!
      desiredVideoSrc = url;
      if (!elVideo.paused) elVideo.pause();
      return;
    }
    if (url === currentVideoSrc) {
      if (elVideo.paused && !document.hidden) elVideo.play().catch(() => {});
      return;
    }

    currentVideoSrc = url;
    desiredVideoSrc = url;
    videoPalette = null;
    const isLocal = isLocalAuraMediaUrl(url);
    videoSampleBlocked = !isLocal;
    videoLastTime = -1;
    videoLastProgressAt = performance.now();
    videoStallRetries = 0;
    setVideoPlayingState(false);

    elVideo.loop = true;
    elVideo.muted = true;
    elVideo.playsInline = true;
    // Only set CORS anonymous on our own Range-serving local host; NEVER stall Apple remote CDN on CORS preflight!
    if (isLocal) elVideo.crossOrigin = 'anonymous';
    else elVideo.removeAttribute('crossorigin');
    elVideo.src = url;
    elVideo.load();

    const startWhenReady = () => {
      if (currentVideoSrc !== url || document.hidden || (IS_WALLPAPER && wallpaperThrottled)) return;
      elVideo.play().then(() => {
        if (currentVideoSrc !== url) return;
        videoLastTime = elVideo.currentTime || 0;
        videoLastProgressAt = performance.now();
        videoStallRetries = 0;
        setVideoPlayingState(true);
        const usesVideoColor = settings.colorTheme === 'theme' || settings.colorTheme === 'album' || settings.colorTheme === 'hybrid';
        if (!IS_WALLPAPER && isLocal && usesVideoColor) {
          lastVideoSampleMs = performance.now();
          setTimeout(() => { if (currentVideoSrc === url && sampleVideoFramePalette()) updatePaletteTargets(true); }, 550);
        }
      }).catch(() => setVideoPlayingState(false));
    };

    if (elVideo.readyState >= 3) startWhenReady();
    else elVideo.addEventListener('canplay', startWhenReady, { once: true });
  }

  function syncBackdropMedia() {
    document.body.classList.remove('backdrop-auto', 'backdrop-fluid', 'backdrop-album', 'backdrop-video');
    document.body.classList.add('backdrop-' + (settings.backdropMode || 'auto'));

    const art = state.artworkUrl || '';
    if (art) {
      const nextSlot = activeBgSlot === 0 ? 1 : 0;
      const elNext = nextSlot === 0 ? elBgA : elBgB;
      const elPrev = activeBgSlot === 0 ? elBgB : elBgA;
      if (elNext.dataset.src !== art) {
        elNext.dataset.src = art;
        elNext.style.backgroundImage = `url("${art}")`;
        elNext.classList.add('is-visible');
        elPrev.classList.remove('is-visible');
        activeBgSlot = nextSlot;
      }
    } else {
      elBgA.classList.remove('is-visible');
      elBgB.classList.remove('is-visible');
    }

    let wantVideo = '';
    if (settings.backdropMode === 'video' && customVideoUrl) {
      wantVideo = customVideoUrl;
    } else if (settings.backdropMode === 'auto') {
      if (state.musicVideoUrl) wantVideo = state.musicVideoUrl;
      else if (customVideoUrl) wantVideo = customVideoUrl;
    }

    if (wantVideo) {
      if (wantVideo !== currentVideoSrc) {
        activateVideoSource(wantVideo);
      }
    } else if (currentVideoSrc || desiredVideoSrc) {
      clearBackdropVideo();
    }
  }

  elVideo.addEventListener('playing', () => {
    if (!currentVideoSrc) return;
    videoLastTime = elVideo.currentTime || 0;
    videoLastProgressAt = performance.now();
    videoStallRetries = 0;
    setVideoPlayingState(true);
  });
  elVideo.addEventListener('timeupdate', () => {
    if (!currentVideoSrc || elVideo.paused) return;
    const t = elVideo.currentTime || 0;
    if (Math.abs(t - videoLastTime) >= 0.03) {
      videoLastTime = t;
      videoLastProgressAt = performance.now();
      videoStallRetries = 0;
    }
  });
  elVideo.addEventListener('ended', () => {
    if (!currentVideoSrc || document.hidden || (IS_WALLPAPER && wallpaperThrottled)) return;
    try { elVideo.currentTime = 0; } catch {}
    elVideo.play().catch(() => {});
  });
  elVideo.addEventListener('error', () => { setVideoPlayingState(false); });

  // Lightweight 1Hz Video Freeze Watchdog: auto-recovers decoder stalls & loop hangs, or falls back to artwork — NEVER stays frozen!
  setInterval(() => {
    if (!currentVideoSrc || document.hidden || (IS_WALLPAPER && wallpaperThrottled)) return;
    if (!elVideo.classList.contains('is-playing')) return;
    const now = performance.now();
    if (elVideo.paused) {
      if (now - videoLastProgressAt >= 1500) {
        videoLastProgressAt = now;
        elVideo.play().catch(() => {});
      }
      return;
    }
    const curT = elVideo.currentTime || 0;
    if (Math.abs(curT - videoLastTime) >= 0.03) {
      videoLastTime = curT;
      videoLastProgressAt = now;
      videoStallRetries = 0;
      return;
    }
    if (now - videoLastProgressAt >= 2500) {
      videoStallRetries++;
      videoLastProgressAt = now;
      if (videoStallRetries <= 2) {
        const dur = Number.isFinite(elVideo.duration) && elVideo.duration > 1 ? elVideo.duration : 0;
        const nudge = (dur > 0 && curT >= dur - 0.35) ? 0.02 : (curT + 0.08);
        try { elVideo.currentTime = nudge; } catch {}
        elVideo.play().catch(() => {});
      } else if (videoStallRetries === 3) {
        const src = currentVideoSrc;
        elVideo.load();
        elVideo.addEventListener('canplay', () => {
          if (currentVideoSrc === src && !document.hidden) elVideo.play().catch(() => {});
        }, { once: true });
      } else {
        setVideoPlayingState(false);
        elVideo.pause();
      }
    }
  }, 1000);

  document.addEventListener('visibilitychange', () => {
    if (document.hidden) {
      if (elVideo && !elVideo.paused) elVideo.pause();
      return;
    }
    ensureRafRunning();
    if (!currentVideoSrc && !desiredVideoSrc) return;
    if (!(IS_WALLPAPER && wallpaperThrottled)) {
      videoLastProgressAt = performance.now();
      videoStallRetries = 0;
      if (desiredVideoSrc && desiredVideoSrc !== currentVideoSrc) activateVideoSource(desiredVideoSrc);
      else if (currentVideoSrc && elVideo.paused) elVideo.play().catch(() => {});
    }
  });

  // =========================================================
  // 6. QUEUE WHEEL BUILD + 3D COVER FLOW CAROUSEL
  // =========================================================
  function makeGradientArt(title, pal) {
    const p = pal?.primary || '#7498f4';
    const s = pal?.secondary || '#162547';
    const a = pal?.accent || '#a9c8ff';
    const initials = (title || 'AP').split(/\s+/).slice(0, 2).map((w) => w[0] || '').join('').toUpperCase();
    return 'data:image/svg+xml;utf8,' + encodeURIComponent(
      `<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 240 240">` +
      `<defs><linearGradient id="g" x1="0" y1="0" x2="1" y2="1"><stop offset="0%" stop-color="${p}"/><stop offset="100%" stop-color="${s}"/></linearGradient></defs>` +
      `<rect width="240" height="240" fill="url(#g)"/>` +
      `<circle cx="195" cy="48" r="68" fill="${a}" fill-opacity="0.28"/>` +
      `<text x="120" y="138" text-anchor="middle" font-family="Segoe UI,sans-serif" font-weight="800" font-size="62" fill="#edf2ff" fill-opacity="0.92">${initials}</text></svg>`
    );
  }

  function normTrackSig(title, artist) {
    return ((title || '').trim().toLowerCase() + '|' + (artist || '').trim().toLowerCase());
  }

  function isTrackMatchingCurrent(item) {
    if (!state.connected || !state.title || !item) return false;
    if (state.trackKey && item.key && item.key === state.trackKey) return true;
    return normTrackSig(item.title, item.artist) === normTrackSig(state.title, state.artist);
  }

  function getQueueItems() {
    if (wheelMode === 'playlist' && loadedWheelPlaylist && Array.isArray(loadedWheelPlaylist.tracks) && loadedWheelPlaylist.tracks.length > 0) {
      const seenPl = new Set();
      const plItems = [];
      for (let i = 0; i < loadedWheelPlaylist.tracks.length; i++) {
        const t = loadedWheelPlaylist.tracks[i];
        if (!t || !t.title) continue;
        const sig = normTrackSig(t.title, t.artist);
        if (seenPl.has(sig)) continue;
        seenPl.add(sig);
        const isCur = isTrackMatchingCurrent(t);
        plItems.push({
          key: t.key || ('pl_' + i + '_' + sig),
          title: t.title,
          artist: t.artist || '',
          album: t.album || loadedWheelPlaylist.title || '',
          artworkUrl: (isCur && state.artworkUrl) ? state.artworkUrl : (t.artworkUrl || loadedWheelPlaylist.artworkUrl || FALLBACK_ART),
          spotifyUri: t.spotifyUri || '',
          isCurrent: isCur
        });
      }
      if (plItems.length > 0) return plItems;
    }

    const items = [];
    const seen = new Set();
    let foundCurrent = false;

    // 1. Preserve EXACT STABLE ORDER of settings.recentTracks (id1 stays #1, id2 stays #2, id3 stays #3!)
    for (const r of (settings.recentTracks || [])) {
      const sig = normTrackSig(r.title, r.artist);
      if (!r.title || seen.has(sig)) continue;
      seen.add(sig);
      const isCur = isTrackMatchingCurrent(r);
      if (isCur) foundCurrent = true;
      items.push({
        key: r.key || sig,
        title: r.title,
        artist: r.artist,
        album: r.album,
        artworkUrl: (isCur && state.artworkUrl) ? state.artworkUrl : (r.artworkUrl || FALLBACK_ART),
        spotifyUri: r.spotifyUri || '',
        isCurrent: isCur
      });
    }

    // 2. Only prepend current track at slot 0 if it's a BRAND-NEW song not yet in the stable list!
    if (state.connected && state.title && !foundCurrent) {
      const curSig = normTrackSig(state.title, state.artist);
      seen.add(curSig);
      items.unshift({
        key: state.trackKey || curSig,
        title: state.title,
        artist: state.artist,
        album: state.album,
        artworkUrl: state.artworkUrl || FALLBACK_ART,
        spotifyUri: '',
        isCurrent: true
      });
    }

    for (const c of CURATED_DEMO_TRACKS) {
      if (items.length >= 9) break;
      const sig = normTrackSig(c.title, c.artist);
      if (seen.has(sig)) continue;
      seen.add(sig);
      items.push({
        key: c.key,
        title: c.title,
        artist: c.artist,
        album: c.album,
        artworkUrl: c.artworkUrl || makeGradientArt(c.title, c.palette),
        isCurrent: false
      });
    }
    return items;
  }

  function updateQueueHeaderUi(trackCount) {
    if (IS_WALLPAPER) return;
    const isPl = wheelMode === 'playlist' && loadedWheelPlaylist && loadedWheelPlaylist.tracks && loadedWheelPlaylist.tracks.length > 0;
    if (elQueueTitle) {
      elQueueTitle.textContent = isPl ? loadedWheelPlaylist.title : tr('continuePlaying');
    }
    if (elQueueSub) {
      const prefix = isPl ? (loadedWheelPlaylist.creator || tr('playlistMode')) : (state.sourceName || 'Spotify');
      elQueueSub.textContent = `${prefix} · ${tr('tracksCount')(trackCount)}`;
    }
    if (elBtnQueueMode) {
      const hasLoadedPl = !!(loadedWheelPlaylist && loadedWheelPlaylist.tracks && loadedWheelPlaylist.tracks.length > 0);
      elBtnQueueMode.hidden = !hasLoadedPl;
      elBtnQueueMode.classList.toggle('is-playlist', isPl);
      elBtnQueueMode.textContent = isPl ? tr('playlistMode') : tr('recentMode');
      elBtnQueueMode.title = isPl ? `${tr('recentMode')} ↔ ${loadedWheelPlaylist.title}` : `${tr('playlistMode')}: ${loadedWheelPlaylist?.title || ''}`;
    }
  }

  function syncQueueRowCurrentBadges(items) {
    const rows = elQueueList.children;
    for (let i = 0; i < items.length && i < rows.length; i++) {
      const row = rows[i];
      const item = items[i];
      const wasCur = row.classList.contains('is-current');
      if (wasCur !== !!item.isCurrent) {
        row.classList.toggle('is-current', !!item.isCurrent);
        const artWrap = row.querySelector('.queue-art-wrap');
        if (artWrap) {
          let eq = artWrap.querySelector('.eq-bars');
          if (item.isCurrent && !eq) {
            eq = document.createElement('div');
            eq.className = 'eq-bars';
            eq.innerHTML = '<i></i><i></i><i></i>';
            artWrap.appendChild(eq);
          } else if (!item.isCurrent && eq) {
            eq.remove();
          }
        }
      }
      const img = row.querySelector('.queue-art-wrap img');
      const wantSrc = item.artworkUrl || FALLBACK_ART;
      if (img && img.dataset.src !== wantSrc) {
        img.dataset.src = wantSrc;
        img.src = wantSrc;
      }
    }
  }

  function renderQueueAndCoverFlow(scrollToCurrentIfExternal = false) {
    if (IS_WALLPAPER) return;
    const prevQueueItems = queueItemsCache;
    const items = getQueueItems();
    queueItemsCache = items;
    updateQueueHeaderUi(items.length);

    const orderSig = wheelMode + '::' + items.map((it) => normTrackSig(it.title, it.artist)).join('||');
    const curIdx = items.findIndex((it) => it.isCurrent);

    // SURGICAL ZERO-REBUILD FAST PATH: when order is unchanged, NEVER wipe innerHTML or reset scroll!
    if (orderSig === lastRenderedOrderSig && elQueueList.children.length === items.length) {
      syncQueueRowCurrentBadges(items);
      if (scrollToCurrentIfExternal && curIdx >= 0) {
        const userBrowsing = wheelDragActive
          || (Date.now() - lastWheelInteractionAt) < 4500
          || elQueuePanel.matches(':hover');
        const recentUserClick = (Date.now() - lastClickedQueueAt) < 4500;
        if ((!userBrowsing && !recentUserClick) || (recentUserClick && curIdx === lastClickedQueueIdx)) {
          if (curIdx !== wheelTargetIdx) animateWheelTo(curIdx);
        }
      }
      if (isCoverFlowOpen) renderCoverFlowCards(items);
      return;
    }

    // Track currently centered item BEFORE rebuild so adding a brand-new track NEVER jolts the user's wheel!
    const prevFocusedItem = elQueueList.children.length ? prevQueueItems[wheelTargetIdx] : null;
    const prevFocusedSig = prevFocusedItem ? normTrackSig(prevFocusedItem.title, prevFocusedItem.artist) : '';
    lastRenderedOrderSig = orderSig;

    const frag = document.createDocumentFragment();
    items.forEach((item, idx) => {
      const btn = document.createElement('button');
      btn.type = 'button';
      btn.className = 'queue-item' + (item.isCurrent ? ' is-current' : '');
      const artSrc = item.artworkUrl || FALLBACK_ART;
      btn.innerHTML = `
        <div class="queue-art-wrap">
          <img src="${artSrc}" data-src="${artSrc}" alt="" loading="lazy" />
          ${item.isCurrent ? '<div class="eq-bars"><i></i><i></i><i></i></div>' : ''}
        </div>
        <div class="queue-copy">
          <div class="queue-track-name"></div>
          <div class="queue-track-artist"></div>
        </div>
        <span class="queue-focus-play" aria-hidden="true">
          <svg viewBox="0 0 24 24" fill="currentColor"><path d="M8 5.5v13l10-6.5-10-6.5Z"/></svg>
        </span>`;
      btn.querySelector('.queue-track-name').textContent = item.title;
      btn.querySelector('.queue-track-artist').textContent = item.artist || 'Spotify';

      btn.addEventListener('click', (e) => {
        if (wheelDragMoved) return;
        const latestItem = queueItemsCache[idx] || item;
        const hitPlayBtn = !!e.target.closest('.queue-focus-play');
        const activeCenter = wheelAnimating ? wheelTargetIdx : wheelFocusedIndex;
        lastWheelInteractionAt = Date.now();
        if (idx !== activeCenter && !hitPlayBtn) {
          animateWheelTo(idx);
        } else {
          lastClickedQueueIdx = idx;
          lastClickedQueueAt = Date.now();
          if (idx !== activeCenter) animateWheelTo(idx);
          if (latestItem.isCurrent) post({ type: 'playPause' });
          else triggerPlayInSpotify(latestItem.title, latestItem.artist, latestItem.artworkUrl, latestItem.spotifyUri, wheelMode === 'playlist');
        }
      });
      btn.addEventListener('dblclick', () => {
        if (wheelDragMoved) return;
        const latestItem = queueItemsCache[idx] || item;
        lastWheelInteractionAt = Date.now();
        lastClickedQueueIdx = idx;
        lastClickedQueueAt = Date.now();
        animateWheelTo(idx);
        if (latestItem.isCurrent) post({ type: 'playPause' });
        else triggerPlayInSpotify(latestItem.title, latestItem.artist, latestItem.artworkUrl, latestItem.spotifyUri, wheelMode === 'playlist');
      });
      frag.appendChild(btn);
    });

    elQueueList.innerHTML = '';
    elQueueList.appendChild(frag);

    updateQueueWheelPadding();
    let targetIdx = curIdx >= 0 ? curIdx : 0;
    if (prevFocusedSig && !scrollToCurrentIfExternal) {
      const keptIdx = items.findIndex((it) => normTrackSig(it.title, it.artist) === prevFocusedSig);
      if (keptIdx >= 0) targetIdx = keptIdx;
    }
    setWheelInstant(targetIdx);
    requestAnimationFrame(() => updateQueueWheelPadding());

    if (isCoverFlowOpen) renderCoverFlowCards(items);
  }

  function wrappedOffset(idx, center, len) {
    if (len <= 1) return 0;
    let diff = idx - center;
    const half = Math.floor(len / 2);
    if (diff > half) diff -= len;
    if (diff < -half) diff += len;
    return diff;
  }

  function renderCoverFlowCards(itemsArg) {
    const items = itemsArg || getQueueItems();
    if (!items.length) return;
    coverFlowIndex = ((coverFlowIndex % items.length) + items.length) % items.length;

    elCoverFlowTrack.innerHTML = '';
    items.forEach((item, idx) => {
      const card = document.createElement('div');
      card.className = 'cf-card' + (idx === coverFlowIndex ? ' is-center' : '');
      const img = document.createElement('img');
      img.src = item.artworkUrl || FALLBACK_ART;
      img.alt = item.title;
      card.appendChild(img);
      applyCoverFlowTransform(card, wrappedOffset(idx, coverFlowIndex, items.length));

      card.addEventListener('click', () => {
        if (idx !== coverFlowIndex) {
          coverFlowIndex = idx;
          updateCoverFlowPositions(items);
        } else {
          if (item.isCurrent) post({ type: 'playPause' });
          else triggerPlayInSpotify(item.title, item.artist, item.artworkUrl, item.spotifyUri, false);
          setCoverFlowOpen(false);
        }
      });
      elCoverFlowTrack.appendChild(card);
    });

    const cur = items[coverFlowIndex];
    elCfTitle.textContent = cur ? cur.title : '—';
    elCfArtist.textContent = cur ? (cur.artist || 'Spotify') : '—';
  }

  function applyCoverFlowTransform(card, offset) {
    const abs = Math.abs(offset);
    if (abs > 3) {
      card.style.opacity = '0';
      card.style.pointerEvents = 'none';
      card.style.transform = `translate3d(${offset * 120}px, 16px, -280px) scale(0.6)`;
      return;
    }
    const sign = Math.sign(offset);
    const tx = offset === 0 ? 0 : sign * (134 + (abs - 1) * 96);
    const tz = offset === 0 ? 88 : -76 - (abs - 1) * 60;
    const ry = offset === 0 ? 0 : -sign * (35 + (abs - 1) * 6);
    const sc = offset === 0 ? 1.09 : Math.max(0.72, 0.92 - (abs - 1) * 0.1);
    card.style.zIndex = String(20 - abs);
    card.style.opacity = String(offset === 0 ? 1 : Math.max(0.35, 0.88 - (abs - 1) * 0.24));
    card.style.pointerEvents = 'auto';
    card.style.filter = offset === 0 ? 'brightness(1.05)' : `brightness(${Math.max(0.55, 0.84 - abs * 0.12)})`;
    card.style.transform = `translate3d(${tx}px, ${offset === 0 ? -8 : 6}px, ${tz}px) rotateY(${ry}deg) scale(${sc})`;
  }

  function updateCoverFlowPositions(itemsArg) {
    const items = itemsArg || getQueueItems();
    const cards = elCoverFlowTrack.querySelectorAll('.cf-card');
    cards.forEach((card, idx) => {
      card.classList.toggle('is-center', idx === coverFlowIndex);
      applyCoverFlowTransform(card, wrappedOffset(idx, coverFlowIndex, items.length));
    });
    const cur = items[coverFlowIndex];
    if (cur) {
      elCfTitle.textContent = cur.title;
      elCfArtist.textContent = cur.artist || 'Spotify';
    }
  }

  function setCoverFlowOpen(open) {
    if (IS_WALLPAPER) return;
    isCoverFlowOpen = open;
    document.body.classList.toggle('coverflow-open', open);
    elCoverFlowStage.classList.toggle('is-active', open);
    elCoverFlowStage.setAttribute('aria-hidden', String(!open));
    elLyricsStage.classList.toggle('is-active', !open);
    $('btnCoverFlow')?.classList.toggle('is-active', open);
    if (open) {
      closePopover();
      renderCoverFlowCards();
    }
  }

  elCoverFlowStage?.addEventListener('wheel', (e) => {
    if (!isCoverFlowOpen) return;
    e.preventDefault();
    const items = getQueueItems();
    if (!items.length) return;
    const dir = e.deltaY > 0 || e.deltaX > 0 ? 1 : -1;
    coverFlowIndex = (coverFlowIndex + dir + items.length) % items.length;
    updateCoverFlowPositions(items);
  }, { passive: false });

  // =========================================================
  // 7. LAUNCH TOAST + POPOVERS + SPOTIFY-STYLE SEARCH & PLAYLIST HUB
  // =========================================================
  const LIKED_SONGS_ART = 'data:image/svg+xml;utf8,' + encodeURIComponent(
    '<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 240 240">' +
    '<defs><linearGradient id="lg" x1="0" y1="0" x2="1" y2="1">' +
    '<stop offset="0%" stop-color="#4f46e5"/><stop offset="55%" stop-color="#7c3aed"/><stop offset="100%" stop-color="#38bdf8"/>' +
    '</linearGradient></defs>' +
    '<rect width="240" height="240" fill="url(#lg)"/>' +
    '<path d="M120 176l-9.2-8.4C78.2 138 56 117.8 56 93c0-20.2 15.8-36 36-36 11.4 0 22.4 5.3 28 13.7C125.6 62.3 136.6 57 148 57c20.2 0 36 15.8 36 36 0 24.8-22.2 45-54.8 74.6L120 176z" fill="#ffffff"/>' +
    '</svg>'
  );

  function triggerPlayInSpotify(title, artist, artworkUrl, spotifyUri = '', fromSearch = false) {
    pendingLaunchTrack = { title, artist, spotifyUri };
    elLaunchArt.src = artworkUrl || FALLBACK_ART;
    elLaunchTitle.textContent = title || 'Spotify';
    elLaunchArtist.textContent = artist || '';
    elLaunchStatus.textContent = tr('startingSpotify');
    if (elLaunchSpinner) elLaunchSpinner.hidden = false;
    if (elLaunchActions) elLaunchActions.hidden = true;
    elLaunchCard.classList.add('is-visible');

    clearTimeout(launchToastTimer);
    launchToastTimer = setTimeout(() => {
      if (elLaunchActions && elLaunchActions.hidden) elLaunchCard.classList.remove('is-visible');
    }, 11000);
    post({ type: 'playInSpotify', title, artist, spotifyUri, fromSearch });
  }

  function triggerPlayPlaylist(pl, offsetTrackUri = '', displayTrack = null) {
    if (!pl) return;
    const title = displayTrack?.title || pl.title || 'Spotify';
    const sub = displayTrack?.artist || pl.creator || tr('playlistMode');
    const art = displayTrack?.artworkUrl || pl.artworkUrl || (pl.id === 'liked_songs' ? LIKED_SONGS_ART : makeGradientArt(pl.title));
    pendingLaunchTrack = { title: pl.title, artist: sub, spotifyUri: pl.spotifyUri || '' };
    elLaunchArt.src = art;
    elLaunchTitle.textContent = title;
    elLaunchArtist.textContent = sub;
    elLaunchStatus.textContent = tr('startingPlaylist');
    if (elLaunchSpinner) elLaunchSpinner.hidden = false;
    if (elLaunchActions) elLaunchActions.hidden = true;
    elLaunchCard.classList.add('is-visible');

    clearTimeout(launchToastTimer);
    launchToastTimer = setTimeout(() => {
      if (elLaunchActions && elLaunchActions.hidden) elLaunchCard.classList.remove('is-visible');
    }, 11000);
    post({
      type: 'playPlaylist',
      title: pl.title || '',
      spotifyUri: pl.spotifyUri || '',
      offsetTrackUri: offsetTrackUri || ''
    });
  }

  function loadPlaylistIntoWheel(detail, showToastAndReveal = true) {
    if (!detail || !Array.isArray(detail.tracks) || !detail.tracks.length) return;
    loadedWheelPlaylist = {
      id: detail.id || '',
      title: detail.title || tr('playlistMode'),
      creator: detail.creator || 'Spotify',
      artworkUrl: detail.artworkUrl || '',
      source: detail.source || 'deezer',
      spotifyUri: detail.spotifyUri || '',
      tracks: detail.tracks.slice(0, 60)
    };
    wheelMode = 'playlist';
    lastRenderedOrderSig = '';
    if (showToastAndReveal && !settings.showQueue) {
      settings.showQueue = true;
      elQueuePanel.classList.remove('is-collapsed');
      elReopenQueue.classList.remove('is-visible');
      post({ type: 'updateSettings', showQueue: true });
    }
    renderQueueAndCoverFlow(false);
    setWheelInstant(0);
    if (elQueueList) {
      elQueueList.classList.remove('is-cascading');
      void elQueueList.offsetWidth;
      elQueueList.classList.add('is-cascading');
    }
    if (showToastAndReveal) {
      showHudToast(tr('loadedToWheel')(loadedWheelPlaylist.title));
    }
  }

  function isPlaylistSaved(pl) {
    if (!pl) return false;
    const list = settings.savedPlaylists || [];
    const pid = (pl.id || '').toLowerCase();
    const ptitle = (pl.title || '').trim().toLowerCase();
    return list.some((s) => (pid && (s.id || '').toLowerCase() === pid) || (ptitle && (s.title || '').trim().toLowerCase() === ptitle));
  }

  function syncHubDockActiveState() {
    const isHubOpen = activePopover === 'search';
    $('btnSearch')?.classList.toggle('is-active', isHubOpen && (hubTab === 'all' || hubTab === 'songs'));
    $('btnPlaylists')?.classList.toggle('is-active', isHubOpen && (hubTab === 'playlists' || hubTab === 'library'));
  }

  function closePopover() {
    activePopover = null;
    elSourcePopover.classList.remove('is-open');
    elSearchDrawer.classList.remove('is-open');
    elStudioPopover.classList.remove('is-open');
    document.body.classList.remove('search-open', 'popover-open');
    $('btnSource')?.classList.remove('is-active');
    $('btnSearch')?.classList.remove('is-active');
    $('btnPlaylists')?.classList.remove('is-active');
    $('btnStudio')?.classList.remove('is-active');
  }

  function openSearchHub(initialTab = 'all', focusInput = false) {
    if (activePopover === 'search') {
      const wantPl = initialTab === 'playlists' || initialTab === 'library';
      const curPl = hubTab === 'playlists' || hubTab === 'library';
      if (wantPl === curPl && !currentDetail) {
        closePopover();
        return;
      }
    } else {
      closePopover();
      activePopover = 'search';
      document.body.classList.add('popover-open', 'search-open');
      elSearchDrawer.classList.add('is-open');
    }
    setHubTab(initialTab);
    if (!playlistsLoadedOnce) fetchBrowsePlaylists(activeMood);
    if (focusInput) setTimeout(() => elSearchInput?.focus(), 70);
  }

  function togglePopover(name) {
    if (name === 'search') {
      openSearchHub('all', true);
      return;
    }
    if (activePopover === name) { closePopover(); return; }
    closePopover();
    activePopover = name;
    document.body.classList.add('popover-open');
    if (name === 'source') {
      elSourcePopover.classList.add('is-open');
      $('btnSource')?.classList.add('is-active');
    } else if (name === 'studio') {
      elStudioPopover.classList.add('is-open');
      $('btnStudio')?.classList.add('is-active');
    }
  }

  function fetchBrowsePlaylists(mood) {
    const q = (mood || activeMood || 'slowed chill').trim();
    activeMood = q;
    playlistsLoadedOnce = true;
    playlistsLoading = true;
    const reqId = String(++browseSeq);
    elMoodChipsRow?.querySelectorAll('.mood-chip').forEach((chip) => {
      chip.classList.toggle('is-selected', chip.dataset.mood === q);
    });
    renderHubView();
    post({ type: 'browsePlaylists', query: q, reqId });
  }

  function closeHubDetail() {
    currentDetail = null;
    autoPlayDetailReqId = 0;
    if (elHubDetailView) elHubDetailView.hidden = true;
    if (elSearchResultsArea) elSearchResultsArea.hidden = false;
  }

  function setHubTab(tab) {
    hubTab = ['all', 'songs', 'playlists', 'library'].includes(tab) ? tab : 'all';
    closeHubDetail();
    elHubTabs?.querySelectorAll('.hub-tab').forEach((btn) => {
      btn.classList.toggle('is-active', btn.dataset.tab === hubTab);
    });
    syncHubDockActiveState();
    renderHubView();
  }

  function renderSkeletonCards(container, count = 8) {
    if (!container) return;
    container.innerHTML = '';
    const frag = document.createDocumentFragment();
    for (let i = 0; i < count; i++) {
      const sk = document.createElement('div');
      sk.className = 'hub-skel-card';
      sk.style.setProperty('--stagger-i', String(i));
      sk.innerHTML = '<div class="hub-skel-box"></div><div class="hub-skel-line w-75"></div><div class="hub-skel-line w-50"></div>';
      frag.appendChild(sk);
    }
    container.appendChild(frag);
  }

  function renderSkeletonRows(container, count = 5) {
    if (!container) return;
    container.innerHTML = '';
    const frag = document.createDocumentFragment();
    for (let i = 0; i < count; i++) {
      const sk = document.createElement('div');
      sk.className = 'hub-skel-row';
      sk.style.setProperty('--stagger-i', String(i));
      sk.innerHTML = '<div class="hub-skel-box hub-skel-thumb"></div><div class="hub-skel-copy"><div class="hub-skel-line w-75"></div><div class="hub-skel-line w-50"></div></div>';
      frag.appendChild(sk);
    }
    container.appendChild(frag);
  }

  function renderSearchTrackRows(container, tracks, numbered = false, playlistContext = null) {
    if (!container) return;
    container.innerHTML = '';
    const frag = document.createDocumentFragment();
    tracks.forEach((t, idx) => {
      const btn = document.createElement('button');
      btn.type = 'button';
      btn.className = 'track-row-btn hub-cascade';
      btn.style.setProperty('--stagger-i', String(Math.min(idx, 10)));
      const art = t.artworkUrl || playlistContext?.artworkUrl || FALLBACK_ART;
      const dur = t.durationMs > 0 ? formatTime(t.durationMs) : '';
      btn.innerHTML = `
        ${numbered ? `<span class="track-row-num">${idx + 1}</span>` : ''}
        <div class="track-row-art">
          <img src="${art}" alt="" loading="lazy" />
          <span class="track-row-play-ov" aria-hidden="true">
            <svg viewBox="0 0 24 24" fill="currentColor"><path d="M8 5.5v13l10-6.5-10-6.5Z"/></svg>
          </span>
        </div>
        <div class="track-row-copy">
          <div class="track-row-title"></div>
          <div class="track-row-artist"></div>
        </div>
        ${dur ? `<span class="track-row-dur">${dur}</span>` : ''}`;
      btn.querySelector('.track-row-title').textContent = t.title || 'Unknown';
      btn.querySelector('.track-row-artist').textContent = t.artist || 'Spotify';
      btn.addEventListener('click', () => {
        if (playlistContext && Array.isArray(playlistContext.tracks) && playlistContext.tracks.length > 0) {
          loadPlaylistIntoWheel(playlistContext, false);
        }
        closePopover();
        if (playlistContext && playlistContext.source === 'spotify' && spotifyConnected && playlistContext.spotifyUri && t.spotifyUri) {
          triggerPlayPlaylist(playlistContext, t.spotifyUri, t);
        } else {
          triggerPlayInSpotify(t.title, t.artist, art, t.spotifyUri || '', true);
        }
      });
      frag.appendChild(btn);
    });
    container.appendChild(frag);
  }

  function renderPlaylistCards(container, playlists, removable = false, staggerOffset = 0) {
    if (!container) return;
    container.innerHTML = '';
    const frag = document.createDocumentFragment();
    playlists.forEach((pl, idx) => {
      const card = document.createElement('div');
      card.className = 'pl-card hub-cascade';
      card.style.setProperty('--stagger-i', String(Math.min(staggerOffset + idx, 10)));
      card.setAttribute('role', 'button');
      card.tabIndex = 0;

      const art = pl.artworkUrl || (pl.id === 'liked_songs' ? LIKED_SONGS_ART : makeGradientArt(pl.title));
      const subText = pl.trackCount > 0
        ? `${pl.creator || 'Spotify'} · ${tr('tracksCount')(pl.trackCount)}`
        : (pl.creator || 'Spotify');

      card.innerHTML = `
        <div class="pl-card-art">
          <img src="${art}" alt="" loading="lazy" />
          <button type="button" class="pl-card-play" title="${tr('playBtn')}" aria-label="${tr('playBtn')}">
            <svg viewBox="0 0 24 24" fill="currentColor"><path d="M8 5.5v13l10-6.5-10-6.5Z"/></svg>
          </button>
          ${removable ? '<button type="button" class="pl-card-rm" title="Remove" aria-label="Remove">×</button>' : ''}
        </div>
        <div class="pl-card-title"></div>
        <div class="pl-card-sub"></div>`;
      card.querySelector('.pl-card-title').textContent = pl.title || 'Playlist';
      card.querySelector('.pl-card-sub').textContent = subText;

      const openOrPlay = () => {
        const canDrillDown = pl.source === 'deezer' || (pl.source === 'spotify' && spotifyConnected);
        if (canDrillDown) {
          openPlaylistDetail(pl, false);
        } else {
          closePopover();
          triggerPlayPlaylist(pl);
        }
      };

      card.addEventListener('click', openOrPlay);
      card.addEventListener('keydown', (e) => {
        if (e.key === 'Enter' || e.key === ' ') {
          e.preventDefault();
          openOrPlay();
        }
      });

      card.querySelector('.pl-card-play')?.addEventListener('click', (e) => {
        e.stopPropagation();
        if (pl.source === 'deezer') {
          openPlaylistDetail(pl, true);
        } else {
          closePopover();
          triggerPlayPlaylist(pl);
        }
      });

      if (removable) {
        card.querySelector('.pl-card-rm')?.addEventListener('click', (e) => {
          e.stopPropagation();
          post({ type: 'removeSavedPlaylist', id: pl.id });
          if (Array.isArray(settings.savedPlaylists)) {
            settings.savedPlaylists = settings.savedPlaylists.filter((s) => s.id !== pl.id);
            renderLibraryTab();
          }
          showHudToast(tr('removedToast'));
        });
      }

      frag.appendChild(card);
    });
    container.appendChild(frag);
  }

  function renderLibraryTab() {
    if (!elLibraryPlaylistsGrid) return;
    const seen = new Set();
    const combined = [];

    // 1. Pinned Liked Songs (uses Spotify Connect live count if linked, else zero-setup instant Spotify launcher!)
    const connectedLiked = (spotifyUserPlaylists || []).find((p) => p.id === 'liked_songs');
    const likedCard = connectedLiked
      ? { ...connectedLiked, artworkUrl: connectedLiked.artworkUrl || LIKED_SONGS_ART }
      : {
          id: 'liked_songs',
          title: tr('likedSongs'),
          creator: tr('likedSongsSub'),
          artworkUrl: LIKED_SONGS_ART,
          trackCount: 0,
          source: 'saved',
          spotifyUri: ''
        };
    seen.add('liked_songs');
    combined.push({ pl: likedCard, removable: false });

    // 2. Live Spotify Connect user playlists (when linked in Studio)
    for (const sp of (spotifyUserPlaylists || [])) {
      const k = (sp.id || sp.title || '').toLowerCase();
      if (!k || seen.has(k)) continue;
      seen.add(k);
      combined.push({ pl: sp, removable: false });
    }

    // 3. Saved personal playlists (added via Spotify URL/Name or ★ Save button)
    for (const sv of (settings.savedPlaylists || [])) {
      const k = (sv.id || sv.title || '').toLowerCase();
      if (!k || seen.has(k)) continue;
      seen.add(k);
      combined.push({ pl: sv, removable: true });
    }

    elLibraryPlaylistsGrid.innerHTML = '';
    // Render removable & non-removable cleanly in a single unified grid with top-down cascade!
    const frag = document.createDocumentFragment();
    combined.forEach(({ pl, removable }, idx) => {
      const holder = document.createElement('div');
      renderPlaylistCards(holder, [pl], removable, idx);
      if (holder.firstElementChild) frag.appendChild(holder.firstElementChild);
    });
    elLibraryPlaylistsGrid.appendChild(frag);
  }

  function openPlaylistDetail(pl, autoPlayFirst = false) {
    if (!pl) return;
    const reqId = ++detailSeq;
    autoPlayDetailReqId = autoPlayFirst ? reqId : 0;

    currentDetail = {
      id: pl.id || '',
      title: pl.title || 'Playlist',
      creator: pl.creator || 'Spotify',
      artworkUrl: pl.artworkUrl || (pl.id === 'liked_songs' ? LIKED_SONGS_ART : makeGradientArt(pl.title)),
      source: pl.source || 'deezer',
      spotifyUri: pl.spotifyUri || '',
      tracks: []
    };

    if (!autoPlayFirst) {
      showDetailViewShell(currentDetail, true);
    } else {
      showHudToast(tr('loadingTracks'));
    }

    post({
      type: 'getPlaylistDetail',
      id: pl.id || '',
      source: pl.source || 'deezer',
      title: pl.title || '',
      creator: pl.creator || '',
      artworkUrl: pl.artworkUrl || '',
      spotifyUri: pl.spotifyUri || '',
      reqId: String(reqId)
    });
  }

  function openArtistDetail(artist) {
    if (!artist) return;
    if (!artist.id) {
      elSearchInput.value = artist.name || '';
      elSearchInput.dispatchEvent(new Event('input'));
      return;
    }
    const reqId = ++detailSeq;
    autoPlayDetailReqId = 0;
    currentDetail = {
      id: artist.id,
      title: artist.name || 'Artist',
      creator: tr('artistTopTracks'),
      artworkUrl: artist.imageUrl || makeGradientArt(artist.name),
      source: 'artist',
      spotifyUri: '',
      tracks: []
    };
    showDetailViewShell(currentDetail, true);
    post({
      type: 'getArtistTopTracks',
      id: artist.id,
      name: artist.name || '',
      imageUrl: artist.imageUrl || '',
      reqId: String(reqId)
    });
  }

  function showDetailViewShell(detail, isLoading = false) {
    if (!elHubDetailView || !detail) return;
    if (elSearchResultsArea) elSearchResultsArea.hidden = true;
    elHubDetailView.hidden = false;

    elHubDetailArt.src = detail.artworkUrl || (detail.id === 'liked_songs' ? LIKED_SONGS_ART : makeGradientArt(detail.title));
    elHubDetailTitle.textContent = detail.title || 'Playlist';
    const trackCount = Array.isArray(detail.tracks) ? detail.tracks.length : 0;
    elHubDetailSub.textContent = isLoading
      ? `${detail.creator || 'Spotify'} · ${tr('loadingTracks')}`
      : `${detail.creator || 'Spotify'} · ${tr('tracksCount')(trackCount)}`;

    if (elBtnDetailPlay) elBtnDetailPlay.textContent = tr('playBtn');
    if (elBtnDetailLoadWheel) {
      elBtnDetailLoadWheel.textContent = tr('loadToWheel');
      elBtnDetailLoadWheel.hidden = isLoading || trackCount === 0;
    }
    if (elBtnDetailSave) {
      const hideSave = detail.source === 'artist' || detail.id === 'liked_songs';
      elBtnDetailSave.hidden = hideSave;
      elBtnDetailSave.textContent = isPlaylistSaved(detail) ? tr('savedBtn') : tr('saveBtn');
    }

    if (isLoading) {
      renderSkeletonRows(elHubDetailTracks, 6);
    } else if (!trackCount) {
      elHubDetailTracks.innerHTML = `<div class="search-empty">${tr('noTracksInPlaylist')}</div>`;
    } else {
      renderSearchTrackRows(elHubDetailTracks, detail.tracks, true, detail);
    }
  }

  function handlePlaylistDetailMessage(reqId, detail) {
    if (reqId && Number(reqId) !== detailSeq) return;
    if (!detail) return;
    currentDetail = detail;

    if (autoPlayDetailReqId && Number(reqId) === autoPlayDetailReqId) {
      autoPlayDetailReqId = 0;
      if (detail.tracks && detail.tracks.length > 0) {
        loadPlaylistIntoWheel(detail, false);
        closePopover();
        const first = detail.tracks[0];
        triggerPlayInSpotify(first.title, first.artist, first.artworkUrl || detail.artworkUrl, first.spotifyUri || '', true);
        return;
      }
    }

    showDetailViewShell(detail, false);
  }

  function renderHubView() {
    if (!elSearchResultsArea) return;
    const q = (elSearchInput?.value || '').trim();
    const lblSongs = $('lblSongsSec');
    const lblArtists = $('lblArtistsSec');
    const lblPl = $('lblPlaylistsSec');
    if (lblSongs) lblSongs.textContent = tr('songsSec');
    if (lblArtists) lblArtists.textContent = tr('artistsSec');
    if (lblPl) lblPl.textContent = q ? tr('playlistsSec') : tr('featuredPlaylistsSec');

    if (hubTab === 'library') {
      elLibraryPanel.hidden = false;
      elMoodChipsRow.hidden = true;
      elSearchEmpty.hidden = true;
      elSearchTopSec.hidden = true;
      elSearchArtistsSec.hidden = true;
      elSearchPlaylistsSec.hidden = true;
      renderLibraryTab();
      return;
    }

    elLibraryPanel.hidden = true;

    if (!q) {
      elSearchTopSec.hidden = true;
      elSearchArtistsSec.hidden = true;

      if (hubTab === 'songs') {
        elMoodChipsRow.hidden = true;
        elSearchPlaylistsSec.hidden = true;
        elSearchEmpty.hidden = false;
        elSearchEmpty.textContent = tr('searchEmpty');
        return;
      }

      // 'all' or 'playlists' with empty query -> show Mood Chips + Featured Playlists (or Top-Down Shimmer Skeletons while loading!)
      elMoodChipsRow.hidden = false;
      if (playlistsLoading) {
        elSearchEmpty.hidden = true;
        elSearchPlaylistsSec.hidden = false;
        renderSkeletonCards(elSearchPlaylistsGrid, 8);
      } else if (featuredPlaylists.length > 0) {
        elSearchEmpty.hidden = true;
        elSearchPlaylistsSec.hidden = false;
        renderPlaylistCards(elSearchPlaylistsGrid, featuredPlaylists.slice(0, 12), false);
      } else {
        elSearchPlaylistsSec.hidden = true;
        elSearchEmpty.hidden = false;
        elSearchEmpty.textContent = tr('searchEmpty');
      }
      return;
    }

    // Active search query results
    elMoodChipsRow.hidden = true;
    const tracks = lastSearchData?.tracks || [];
    const artists = lastSearchData?.artists || [];
    const playlists = lastSearchData?.playlists || [];

    const showTracks = (hubTab === 'all' || hubTab === 'songs') && tracks.length > 0;
    const showArtists = hubTab === 'all' && artists.length > 0;
    const showPlaylists = (hubTab === 'all' || hubTab === 'playlists') && playlists.length > 0;

    elSearchTopSec.hidden = !showTracks;
    if (showTracks) {
      renderSearchTrackRows(elSearchTracksGrid, tracks.slice(0, hubTab === 'songs' ? 12 : 5), false, null);
    }

    elSearchArtistsSec.hidden = !showArtists;
    if (showArtists) {
      elSearchArtistsRow.innerHTML = '';
      artists.forEach((a, idx) => {
        const chip = document.createElement('button');
        chip.type = 'button';
        chip.className = 'artist-chip hub-cascade';
        chip.style.setProperty('--stagger-i', String(Math.min(idx, 8)));
        chip.innerHTML = `<img src="${a.imageUrl || FALLBACK_ART}" alt="" /><span></span>`;
        chip.querySelector('span').textContent = a.name;
        chip.addEventListener('click', () => openArtistDetail(a));
        elSearchArtistsRow.appendChild(chip);
      });
    }

    elSearchPlaylistsSec.hidden = !showPlaylists;
    if (showPlaylists) {
      renderPlaylistCards(elSearchPlaylistsGrid, playlists.slice(0, hubTab === 'playlists' ? 12 : 4), false);
    }

    const anyVisible = showTracks || showArtists || showPlaylists;
    elSearchEmpty.hidden = anyVisible;
    if (!anyVisible) {
      elSearchEmpty.textContent = lastSearchData ? tr('noResults') : tr('searching');
    }
  }

  function renderSearchResults(reqId, data) {
    if (reqId && Number(reqId) !== searchSeq) return;
    lastSearchData = data || { tracks: [], artists: [], playlists: [] };
    closeHubDetail();
    renderHubView();
  }

  elSourcePopover?.querySelectorAll('.source-row').forEach((row) => {
    row.addEventListener('pointerenter', () => {
      elSourceGlide.style.opacity = '1';
      elSourceGlide.style.transform = `translateY(${row.offsetTop - 8}px)`;
    });
    row.addEventListener('click', () => {
      post({ type: 'setSource', source: row.dataset.source });
      closePopover();
    });
  });
  elSourcePopover?.addEventListener('pointerleave', () => { elSourceGlide.style.opacity = '0'; });

  elHubTabs?.querySelectorAll('.hub-tab').forEach((btn) => {
    btn.addEventListener('click', () => setHubTab(btn.dataset.tab));
  });

  elMoodChipsRow?.querySelectorAll('.mood-chip').forEach((chip) => {
    chip.addEventListener('click', () => {
      const mood = chip.dataset.mood || 'slowed chill';
      fetchBrowsePlaylists(mood);
    });
  });

  elBtnHubBack?.addEventListener('click', () => closeHubDetail());

  elBtnDetailPlay?.addEventListener('click', () => {
    if (!currentDetail) return;
    const d = currentDetail;
    if (d.tracks && d.tracks.length > 0) loadPlaylistIntoWheel(d, false);
    closePopover();
    if (d.source === 'spotify' && spotifyConnected && d.spotifyUri) {
      triggerPlayPlaylist(d);
    } else if (d.tracks && d.tracks.length > 0) {
      const first = d.tracks[0];
      triggerPlayInSpotify(first.title, first.artist, first.artworkUrl || d.artworkUrl, first.spotifyUri || '', true);
    } else {
      triggerPlayPlaylist(d);
    }
  });

  elBtnDetailLoadWheel?.addEventListener('click', () => {
    if (!currentDetail || !currentDetail.tracks || !currentDetail.tracks.length) return;
    loadPlaylistIntoWheel(currentDetail, true);
    closePopover();
  });

  elBtnDetailSave?.addEventListener('click', () => {
    if (!currentDetail) return;
    const d = currentDetail;
    post({
      type: 'savePlaylist',
      id: d.id,
      title: d.title,
      creator: d.creator,
      artworkUrl: d.artworkUrl,
      source: d.source,
      spotifyUri: d.spotifyUri || '',
      trackCount: d.tracks ? d.tracks.length : 0
    });
    elBtnDetailSave.textContent = tr('savedBtn');
    showHudToast(tr('savedToast')(d.title));
  });

  const submitSaveLibraryPlaylist = () => {
    const val = (elLibAddInput?.value || '').trim();
    if (!val) return;
    post({ type: 'savePlaylist', input: val });
    elLibAddInput.value = '';
    showHudToast(tr('savedToast')(val.length > 34 ? val.slice(0, 34) + '…' : val));
  };
  elBtnLibAdd?.addEventListener('click', submitSaveLibraryPlaylist);
  elLibAddInput?.addEventListener('keydown', (e) => {
    if (e.key === 'Enter') {
      e.preventDefault();
      submitSaveLibraryPlaylist();
    }
  });

  elSearchInput?.addEventListener('input', () => {
    const q = elSearchInput.value.trim();
    elBtnClearSearch.hidden = !q;
    clearTimeout(searchTimer);
    closeHubDetail();
    if (q && hubTab === 'library') {
      hubTab = 'all';
      elHubTabs?.querySelectorAll('.hub-tab').forEach((btn) => btn.classList.toggle('is-active', btn.dataset.tab === 'all'));
      syncHubDockActiveState();
    }
    if (!q) {
      lastSearchData = null;
      renderHubView();
      return;
    }
    lastSearchData = null;
    elSearchArtistsSec.hidden = true;
    elMoodChipsRow.hidden = true;
    elLibraryPanel.hidden = true;
    elSearchEmpty.hidden = true;
    if (hubTab === 'playlists') {
      elSearchTopSec.hidden = true;
      elSearchPlaylistsSec.hidden = false;
      renderSkeletonCards(elSearchPlaylistsGrid, 8);
    } else {
      elSearchPlaylistsSec.hidden = true;
      elSearchTopSec.hidden = false;
      renderSkeletonRows(elSearchTracksGrid, 5);
    }
    searchTimer = setTimeout(() => {
      const reqId = String(++searchSeq);
      post({ type: 'search', query: q, reqId });
    }, 220);
  });

  elBtnClearSearch?.addEventListener('click', () => {
    elSearchInput.value = '';
    elSearchInput.dispatchEvent(new Event('input'));
    elSearchInput.focus();
  });

  // Cursor-tracking Spatial Spotlight & 1px Rim Light (Cached rect + rAF-throttled -> ZERO 1000Hz mouse lag!)
  if (!IS_WALLPAPER) {
    document.querySelectorAll('.liquid-glass').forEach((el) => {
      let cachedRect = null;
      let moveRaf = 0;
      let lastX = 0;
      let lastY = 0;
      el.addEventListener('pointerenter', () => {
        cachedRect = el.getBoundingClientRect();
        el.classList.add('is-hovered');
      });
      el.addEventListener('pointerleave', () => {
        cachedRect = null;
        el.classList.remove('is-hovered');
      });
      el.addEventListener('pointermove', (e) => {
        if (performance.now() < wheelBusyUntil) return;
        lastX = e.clientX;
        lastY = e.clientY;
        if (moveRaf) return;
        moveRaf = requestAnimationFrame(() => {
          moveRaf = 0;
          const rect = cachedRect || el.getBoundingClientRect();
          el.style.setProperty('--mx', (lastX - rect.left).toFixed(0) + 'px');
          el.style.setProperty('--my', (lastY - rect.top).toFixed(0) + 'px');
        });
      }, { passive: true });
    });

    document.querySelectorAll('[data-drag-handle="stage"]').forEach((el) => {
      el.addEventListener('pointerdown', (e) => {
        if (e.button === 0) post({ type: 'dragStart', window: 'stage' });
      });
      el.addEventListener('dblclick', () => post({ type: 'toggleFullscreen' }));
    });

    // Collapsible Top-Left Brand Orb (Click music wave icon to collapse/expand!)
    $('btnBrandToggle')?.addEventListener('click', (e) => {
      e.stopPropagation();
      const next = !settings.brandCollapsed;
      settings.brandCollapsed = next;
      elBrandChip?.classList.toggle('is-collapsed', next);
      post({ type: 'updateSettings', brandCollapsed: next });
    });

    $('btnTopWallpaper')?.addEventListener('click', () => post({ type: 'toggleWallpaper', enabled: !settings.wallpaperEnabled }));
    $('btnTopCopy')?.addEventListener('click', copyCurrentQuote);
    $('btnTopZen')?.addEventListener('click', () => toggleZenMode());
    $('btnTopMini')?.addEventListener('click', () => post({ type: 'switchToMini' }));
    $('btnTopFullscreen')?.addEventListener('click', () => post({ type: 'toggleFullscreen' }));
    $('btnTopClose')?.addEventListener('click', () => post({ type: 'switchToMini' }));

    $('btnSource')?.addEventListener('click', () => togglePopover('source'));
    $('btnSearch')?.addEventListener('click', () => openSearchHub('all', true));
    $('btnPlaylists')?.addEventListener('click', () => openSearchHub('playlists', false));
    $('btnStudio')?.addEventListener('click', () => togglePopover('studio'));
    $('btnPrev')?.addEventListener('click', () => post({ type: 'prev' }));
    $('btnPlayPause')?.addEventListener('click', () => post({ type: 'playPause' }));
    $('btnNext')?.addEventListener('click', () => post({ type: 'next' }));
    const toggleLyrics = () => {
      const next = !settings.showLyrics;
      settings.showLyrics = next;
      document.body.classList.toggle('no-lyrics', !next);
      $('btnLyrics')?.classList.toggle('is-active', next);
      $('togLyrics')?.classList.toggle('is-on', next);
      if (next) renderCenterStageContent();
      showHudToast(next ? tr('lyricsOn') : tr('lyricsOff'));
      post({ type: 'updateSettings', showLyrics: next });
    };

    $('btnArtCoverFlow')?.addEventListener('click', () => setCoverFlowOpen(!isCoverFlowOpen));
    $('btnCoverFlow')?.addEventListener('click', () => setCoverFlowOpen(!isCoverFlowOpen));
    $('btnLyrics')?.addEventListener('click', toggleLyrics);
    $('togLyrics')?.addEventListener('click', toggleLyrics);
    $('btnToMini')?.addEventListener('click', () => post({ type: 'switchToMini' }));
    elLaunchSpotifyBtn?.addEventListener('click', () => post({ type: 'launchSpotify' }));

    // Optimistic 0ms Queue collapse/expand — ZERO lyric or track reset!
    const setQueueVisible = (visible) => {
      settings.showQueue = visible;
      elQueuePanel.classList.toggle('is-collapsed', !visible);
      elReopenQueue.classList.toggle('is-visible', !visible);
      if (visible) {
        updateQueueWheelPadding();
        requestAnimationFrame(() => updateQueueWheelTransforms());
      }
      post({ type: 'updateSettings', showQueue: visible });
    };
    $('btnCollapseQueue')?.addEventListener('click', () => setQueueVisible(false));
    elReopenQueue?.addEventListener('click', () => setQueueVisible(true));
    elBtnQueueMode?.addEventListener('click', () => {
      if (!loadedWheelPlaylist || !loadedWheelPlaylist.tracks || !loadedWheelPlaylist.tracks.length) return;
      wheelMode = wheelMode === 'playlist' ? 'recent' : 'playlist';
      lastRenderedOrderSig = '';
      renderQueueAndCoverFlow(false);
    });

    syncVolumeUi(state.volume ?? 100, !!state.muted);

    // Double-click volume percentage to snap cleanly back to 100%
    $('volumeVal')?.addEventListener('dblclick', () => {
      state.volume = 100;
      state.muted = false;
      syncVolumeUi(100, false);
      post({ type: 'setVolume', volume: 100 });
      showHudToast(tr('volToast')(100));
    });

    // Mouse-wheel Spotify volume right over the Bottom Dock! (0..200%)
    $('glassDock')?.addEventListener('wheel', (e) => {
      e.preventDefault();
      const delta = e.deltaY < 0 ? 5 : -5;
      const nextVol = Math.max(0, Math.min(200, (state.muted ? 0 : (state.volume ?? 100)) + delta));
      state.volume = nextVol;
      state.muted = nextVol === 0;
      syncVolumeUi(nextVol, state.muted);
      post({ type: 'setVolume', volume: nextVol });
      showHudToast(tr('volToast')(nextVol));
    }, { passive: false });

    // Double-click empty background to toggle Zen Mode!
    $('backdropLayer')?.addEventListener('dblclick', () => toggleZenMode());

    // Language Switcher (EN default / VI)
    $('langSwitch')?.querySelectorAll('.lang-btn').forEach((btn) => {
      btn.addEventListener('click', () => {
        const nextLang = btn.dataset.lang === 'vi' ? 'vi' : 'en';
        if (settings.language === nextLang) return;
        settings.language = nextLang;
        applyLanguage();
        post({ type: 'updateSettings', language: nextLang });
      });
    });

    // QoL Studio handlers: Per-Track Sync Offset, Lyric Style, Reload Lyrics, Bg Dim & Blur, Autostart
    document.querySelectorAll('.offset-btn').forEach((btn) => {
      btn.addEventListener('click', () => {
        const nextOff = Math.max(-4000, Math.min(4000, getCurrentTrackOffsetMs() + Number(btn.dataset.delta)));
        setCurrentTrackOffsetMs(nextOff);
        showHudToast(`Lyric Sync: ${formatOffset(nextOff)}`);
      });
    });
    $('btnOffsetReset')?.addEventListener('click', () => {
      setCurrentTrackOffsetMs(0);
      showHudToast(tr('syncDefault'));
    });
    $('btnReloadLyrics')?.addEventListener('click', () => {
      lastFallbackBadgeSig = '';
      post({ type: 'reloadLyrics' });
      showHudToast(tr('reloadingLyrics'));
    });
    $('bgDimSlider')?.addEventListener('input', (e) => {
      const v = Number(e.target.value);
      settings.bgDim = v;
      $('bgDimVal').textContent = v + '%';
      document.documentElement.style.setProperty('--bg-dim', (v / 100).toFixed(2));
      post({ type: 'updateSettings', bgDim: v });
    });
    $('bgBlurSlider')?.addEventListener('input', (e) => {
      const v = Number(e.target.value);
      settings.bgBlur = v;
      $('bgBlurVal').textContent = v + 'px';
      document.documentElement.style.setProperty('--bg-blur', v + 'px');
      post({ type: 'updateSettings', bgBlur: v });
    });
    $('togAutostart')?.addEventListener('click', () => {
      const next = !settings.startWithWindows;
      post({ type: 'updateSettings', startWithWindows: next });
      showHudToast(next ? tr('autostartOn') : tr('autostartOff'));
    });

    // Spotify Connect PKCE handlers (100% silent zero-popup switching for ANY song!)
    $('btnConnectSpotify')?.addEventListener('click', () => {
      const cid = ($('spotifyClientIdInput')?.value || '').trim();
      if (cid.length < 16) {
        showHudToast(tr('connectFailed'));
        return;
      }
      post({ type: 'connectSpotify', clientId: cid });
    });
    $('btnDisconnectSpotify')?.addEventListener('click', () => post({ type: 'disconnectSpotify' }));
    $('btnSpotifyDash')?.addEventListener('click', () => post({ type: 'openSpotifyDashboard' }));

    $('btnLaunchOpenSpotify')?.addEventListener('click', () => {
      elLaunchCard.classList.remove('is-visible');
      if (pendingLaunchTrack) {
        post({ type: 'openInSpotifyExplicit', title: pendingLaunchTrack.title, artist: pendingLaunchTrack.artist, spotifyUri: pendingLaunchTrack.spotifyUri });
      }
    });
    $('btnLaunchSetupSync')?.addEventListener('click', () => {
      elLaunchCard.classList.remove('is-visible');
      togglePopover('studio');
      setTimeout(() => $('spotifyClientIdInput')?.focus(), 140);
    });

    const handleSeekEvent = (e) => {
      if (!state.durationMs) return;
      const rect = elDockProgress.getBoundingClientRect();
      const ratio = Math.max(0, Math.min(1, (e.clientX - rect.left) / rect.width));
      const posMs = Math.round(ratio * state.durationMs);
      state.positionMs = posMs;
      state.updatedAtMs = Date.now();
      syncPlaybackClock(posMs, state.updatedAtMs, state.isPlaying, true);
      lastDockProgRatio = ratio;
      elDockProgressFill.style.transform = `scaleX(${ratio.toFixed(4)})`;
      post({ type: 'seek', positionMs: posMs });
    };
    elDockProgress?.addEventListener('pointerdown', (e) => {
      handleSeekEvent(e);
      const onMove = (ev) => handleSeekEvent(ev);
      const onUp = () => { window.removeEventListener('pointermove', onMove); window.removeEventListener('pointerup', onUp); };
      window.addEventListener('pointermove', onMove);
      window.addEventListener('pointerup', onUp);
    });

    [elLyricPrev, elLyricNext].forEach((el) => {
      el?.addEventListener('click', () => {
        const ms = Number(el.dataset.seek);
        if (!Number.isNaN(ms) && ms > 0) post({ type: 'seek', positionMs: ms });
      });
    });

    $('chkWallpaper')?.addEventListener('change', (e) => post({ type: 'toggleWallpaper', enabled: e.target.checked }));
    $('segBackdrop')?.querySelectorAll('.seg-btn').forEach((b) => b.addEventListener('click', () => post({ type: 'updateSettings', backdropMode: b.dataset.val })));
    $('segVibe')?.querySelectorAll('.seg-btn').forEach((b) => b.addEventListener('click', () => post({ type: 'updateSettings', vibeMode: b.dataset.val })));
    $('segTheme')?.querySelectorAll('.seg-btn').forEach((b) => b.addEventListener('click', () => post({ type: 'updateSettings', colorTheme: b.dataset.val })));
    $('segLyricStyle')?.querySelectorAll('.seg-btn').forEach((b) => b.addEventListener('click', () => {
      settings.lyricStyle = b.dataset.val;
      $('segLyricStyle')?.querySelectorAll('.seg-btn').forEach((x) => x.classList.toggle('is-selected', x.dataset.val === settings.lyricStyle));
      updateLyricModeBadge();
      renderCenterStageContent();
      post({ type: 'updateSettings', lyricStyle: b.dataset.val });
    }));
    $('btnPickVideo')?.addEventListener('click', () => post({ type: 'pickCustomVideo' }));
    $('togEdgeGlow')?.addEventListener('click', () => post({ type: 'updateSettings', showEdgeGlow: !settings.showEdgeGlow }));
    $('togClock')?.addEventListener('click', () => post({ type: 'updateSettings', showClock: !settings.showClock }));
    $('tog24h')?.addEventListener('click', () => post({ type: 'updateSettings', clock24Hour: !settings.clock24Hour }));
    $('togShuffle')?.addEventListener('click', () => post({ type: 'toggleShuffle' }));
    $('togRepeat')?.addEventListener('click', () => post({ type: 'cycleRepeat' }));
    $('btnMute')?.addEventListener('click', () => {
      const nextMuted = !state.muted;
      state.muted = nextMuted;
      if (!nextMuted && state.volume === 0) state.volume = 40;
      syncVolumeUi(state.volume, state.muted);
      post({ type: 'toggleMute' });
      showHudToast(nextMuted ? tr('mutedOn') : tr('mutedOff'));
    });
    const elVolSlider = $('volumeSlider');
    elVolSlider?.addEventListener('pointerdown', () => { isDraggingVolume = true; });
    window.addEventListener('pointerup', () => { isDraggingVolume = false; }, { passive: true });
    window.addEventListener('pointercancel', () => { isDraggingVolume = false; }, { passive: true });
    elVolSlider?.addEventListener('input', (e) => {
      let v = Math.max(0, Math.min(200, Number(e.target.value)));
      // Subtle magnetic detent around 100% so landing on exact 100% feels effortless
      if (v >= 98 && v <= 102) v = 100;
      state.volume = v;
      state.muted = v === 0;
      syncVolumeUi(v, state.muted);
      post({ type: 'setVolume', volume: v });
    });

    document.addEventListener('pointerdown', (e) => {
      if (activePopover && !e.target.closest('.dock-anchor')) closePopover();
      if (elLaunchCard.classList.contains('is-visible') && !e.target.closest('.launch-card')) {
        elLaunchCard.classList.remove('is-visible');
      }
    });

    document.addEventListener('keydown', (e) => {
      const inInput = e.target && (e.target.tagName === 'INPUT' || e.target.tagName === 'TEXTAREA');
      if (e.key === 'Escape') {
        if (activePopover) closePopover();
        else if (isCoverFlowOpen) setCoverFlowOpen(false);
        else if (isZenMode) toggleZenMode(false);
        return;
      }
      if ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === 'k') { e.preventDefault(); togglePopover('search'); return; }
      if ((e.ctrlKey || e.metaKey) && e.shiftKey && e.key.toLowerCase() === 'c') { e.preventDefault(); copyCurrentQuote(); return; }
      if (e.key === 'F11') { e.preventDefault(); post({ type: 'toggleFullscreen' }); return; }
      if (inInput) return;

      const k = e.key.toLowerCase();
      if (e.code === 'Space') { e.preventDefault(); post({ type: 'playPause' }); }
      else if (e.key === '[' || e.key === ']') {
        const delta = e.key === '[' ? -100 : 100;
        const nextOff = Math.max(-4000, Math.min(4000, getCurrentTrackOffsetMs() + delta));
        setCurrentTrackOffsetMs(nextOff);
        showHudToast(`Lyric Sync: ${formatOffset(nextOff)}`);
      }
      else if (k === 'p') openSearchHub('playlists', false);
      else if (k === 'c') setCoverFlowOpen(!isCoverFlowOpen);
      else if (k === 'l') toggleLyrics();
      else if (k === 'q') {
        const nextQ = !settings.showQueue;
        settings.showQueue = nextQ;
        elQueuePanel.classList.toggle('is-collapsed', !nextQ);
        elReopenQueue.classList.toggle('is-visible', !nextQ);
        post({ type: 'updateSettings', showQueue: nextQ });
      }
      else if (k === 'h') toggleZenMode();
      else if (k === 'm') {
        const nextMuted = !state.muted;
        state.muted = nextMuted;
        if (!nextMuted && state.volume === 0) state.volume = 40;
        syncVolumeUi(state.volume, state.muted);
        post({ type: 'toggleMute' });
        showHudToast(nextMuted ? tr('mutedOn') : tr('mutedOff'));
      }
      else if (e.key === 'ArrowUp' || e.key === 'ArrowDown') {
        e.preventDefault();
        const nextVol = Math.max(0, Math.min(200, (state.muted ? 0 : (state.volume ?? 100)) + (e.key === 'ArrowUp' ? 5 : -5)));
        state.volume = nextVol; state.muted = nextVol === 0;
        syncVolumeUi(nextVol, state.muted);
        post({ type: 'setVolume', volume: nextVol });
        showHudToast(tr('volToast')(nextVol));
      }
      else if (isCoverFlowOpen && (e.key === 'ArrowLeft' || e.key === 'ArrowRight')) {
        const items = getQueueItems();
        coverFlowIndex = (coverFlowIndex + (e.key === 'ArrowRight' ? 1 : -1) + items.length) % items.length;
        updateCoverFlowPositions(items);
      }
      else if (!isCoverFlowOpen && (e.key === 'ArrowLeft' || e.key === 'ArrowRight')) {
        if (e.shiftKey) {
          post({ type: e.key === 'ArrowRight' ? 'next' : 'prev' });
        } else if (state.durationMs > 0) {
          const nextPos = Math.max(0, Math.min(state.durationMs, getEstimatedPosMs() + (e.key === 'ArrowRight' ? 5000 : -5000)));
          state.positionMs = nextPos; state.updatedAtMs = Date.now();
          syncPlaybackClock(nextPos, state.updatedAtMs, state.isPlaying, true);
          post({ type: 'seek', positionMs: nextPos });
          showHudToast(e.key === 'ArrowRight' ? tr('seekFwd') : tr('seekBack'));
        }
      }
    });
  }

  function formatOffset(ms) {
    const s = (ms / 1000).toFixed(2).replace(/0$/, '');
    return (ms >= 0 ? '+' : '') + s + 's';
  }

  function updateOffsetLabel() {
    const el = $('btnOffsetReset');
    if (el) el.textContent = formatOffset(getCurrentTrackOffsetMs());
  }

  function toggleZenMode(force) {
    isZenMode = typeof force === 'boolean' ? force : !isZenMode;
    document.body.classList.toggle('zen-mode', isZenMode);
    $('btnTopZen')?.classList.toggle('is-active', isZenMode);
    if (isZenMode) closePopover();
    showHudToast(isZenMode ? tr('zenOn') : tr('zenOff'));
  }

  function copyCurrentQuote() {
    const lyricText = (elLyricCurrent && !elLyricShell.hidden) ? (lastRenderedLyricText || elLyricCurrent.textContent || '').trim() : '';
    const text = (lyricText && lyricText !== '♪  ♪  ♪')
      ? `"${lyricText}" — ${state.title}${state.artist ? ' · ' + state.artist : ''}`
      : `${state.title || 'AuraPlay'}${state.artist ? ' — ' + state.artist : ''}`;
    post({ type: 'copyText', text });
    try { navigator.clipboard?.writeText(text); } catch {}
    showHudToast(tr('copied'));
  }

  function applyLanguage() {
    document.documentElement.lang = langKey();
    if (IS_WALLPAPER) return;

    $('langSwitch')?.querySelectorAll('.lang-btn').forEach((b) => {
      b.classList.toggle('is-selected', b.dataset.lang === langKey());
    });

    if ($('topWallpaperLabel')) $('topWallpaperLabel').textContent = settings.wallpaperEnabled ? tr('wallpaperOn') : tr('wallpaperOff');
    if ($('wallpaperStatusText')) $('wallpaperStatusText').textContent = settings.wallpaperEnabled ? tr('wpStatusOn')(wallpaperAttachMode) : tr('wpStatusOff');
    if ($('lblBackdrop')) $('lblBackdrop').textContent = tr('backdrop');
    if ($('lblVibe')) $('lblVibe').textContent = tr('vibe');
    if ($('lblColor')) $('lblColor').textContent = tr('color');
    if ($('lblLyricStyle')) $('lblLyricStyle').textContent = tr('lyricStyle');
    if ($('lblSync')) $('lblSync').textContent = tr('sync');
    if ($('btnReloadLyrics')) $('btnReloadLyrics').textContent = tr('reload');
    if ($('lblDim')) $('lblDim').textContent = tr('dim');
    if ($('lblBlur')) $('lblBlur').textContent = tr('blur');
    if ($('togLyrics')) $('togLyrics').textContent = tr('lyrics');
    if ($('togEdgeGlow')) $('togEdgeGlow').textContent = tr('edgeGlow');
    if ($('togClock')) $('togClock').textContent = tr('clock');
    if ($('togShuffle')) $('togShuffle').textContent = tr('shuffle');
    if ($('togAutostart')) $('togAutostart').textContent = tr('autostart');
    if ($('launchSpotifyLabel')) $('launchSpotifyLabel').textContent = tr('openSpotify');
    if ($('customVideoLabel')) $('customVideoLabel').textContent = settings.customVideoName ? `Video: ${settings.customVideoName}` : tr('pickVideo');

    const bdMap = { auto: 'bdAuto', album: 'bdAlbum', fluid: 'bdFluid', video: 'bdVideo' };
    $('segBackdrop')?.querySelectorAll('.seg-btn').forEach((b) => { if (bdMap[b.dataset.val]) b.textContent = tr(bdMap[b.dataset.val]); });
    const vibeMap = { auto: 'vibeAuto', chill: 'vibeChill', groove: 'vibeGroove', rock: 'vibeRock' };
    $('segVibe')?.querySelectorAll('.seg-btn').forEach((b) => { if (vibeMap[b.dataset.val]) b.textContent = tr(vibeMap[b.dataset.val]); });
    const colMap = { theme: 'colTheme', vibe: 'colVibe', hybrid: 'colHybrid', navy: 'colNavy' };
    $('segTheme')?.querySelectorAll('.seg-btn').forEach((b) => { if (colMap[b.dataset.val]) b.textContent = tr(colMap[b.dataset.val]); });
    const lsMap = { auto: 'lsAuto', line: 'lsLine', vocal: 'lsVocal' };
    $('segLyricStyle')?.querySelectorAll('.seg-btn').forEach((b) => { if (lsMap[b.dataset.val]) b.textContent = tr(lsMap[b.dataset.val]); });
    updateLyricModeBadge();

    if (elSearchInput) elSearchInput.placeholder = tr('searchPlaceholder');
    if (elSearchEmpty && !elSearchInput?.value?.trim()) elSearchEmpty.textContent = tr('searchEmpty');
    if ($('tabHubAll')) $('tabHubAll').textContent = tr('tabAll');
    if ($('tabHubSongs')) $('tabHubSongs').textContent = tr('tabSongs');
    if ($('tabHubPlaylists')) $('tabHubPlaylists').textContent = tr('tabPlaylists');
    if ($('tabHubLibrary')) $('tabHubLibrary').textContent = tr('tabLibrary');
    if ($('lblSongsSec')) $('lblSongsSec').textContent = tr('songsSec');
    if ($('lblArtistsSec')) $('lblArtistsSec').textContent = tr('artistsSec');
    if ($('lblPlaylistsSec')) $('lblPlaylistsSec').textContent = (elSearchInput?.value?.trim() ? tr('playlistsSec') : tr('featuredPlaylistsSec'));
    if ($('lblMyPlaylists')) $('lblMyPlaylists').textContent = tr('myPlaylists');
    if (elLibAddInput) elLibAddInput.placeholder = tr('libAddPlaceholder');
    if (elBtnLibAdd) elBtnLibAdd.textContent = tr('libAddBtn');
    if (elBtnDetailPlay) elBtnDetailPlay.textContent = tr('playBtn');
    if (elBtnDetailLoadWheel) elBtnDetailLoadWheel.textContent = tr('loadToWheel');
    if (elBtnDetailSave && currentDetail) elBtnDetailSave.textContent = isPlaylistSaved(currentDetail) ? tr('savedBtn') : tr('saveBtn');

    const repBtn = $('togRepeat');
    if (repBtn) {
      repBtn.textContent = state.repeatMode === 'Track' ? tr('repeat1') : state.repeatMode === 'List' ? tr('repeatAll') : tr('repeat');
    }
    if (queueItemsCache.length) {
      updateQueueHeaderUi(queueItemsCache.length);
    }
    if (!state.title && elDockTitle) elDockTitle.textContent = tr('noTrack');
    if (!state.connected) renderCenterStageContent();
  }

  // =========================================================
  // 8. APPLY STATE & SETTINGS
  // =========================================================
  function syncVolumeUi(vol, muted) {
    const clamped = Math.max(0, Math.min(200, Math.round(Number(vol) || 0)));
    const effective = muted ? 0 : clamped;
    const isBoost = effective > 100;
    const vs = $('volumeSlider');
    if (vs) {
      vs.value = effective;
      vs.style.setProperty('--vol-pct', (effective / 2).toFixed(1) + '%');
      vs.classList.toggle('is-boost', isBoost);
    }
    const vv = $('volumeVal');
    if (vv) {
      vv.textContent = effective + '%';
      vv.classList.toggle('is-boost', isBoost);
    }
    $('btnMute')?.classList.toggle('is-muted', !!muted || effective === 0);
  }

  function applyTick(t) {
    if (!t) return;
    state.positionMs = t.positionMs ?? state.positionMs;
    state.durationMs = t.durationMs ?? state.durationMs;
    state.updatedAtMs = t.updatedAtMs ?? state.updatedAtMs;
    const playChanged = typeof t.isPlaying === 'boolean' && t.isPlaying !== state.isPlaying;
    if (typeof t.isPlaying === 'boolean') state.isPlaying = t.isPlaying;
    if (typeof t.volume === 'number') state.volume = t.volume;
    if (typeof t.muted === 'boolean') state.muted = t.muted;
    if (typeof t.volumeAvailable === 'boolean') state.volumeAvailable = t.volumeAvailable;
    if (typeof t.shuffle === 'boolean') state.shuffle = t.shuffle;
    if (typeof t.repeatMode === 'string') state.repeatMode = t.repeatMode;

    syncPlaybackClock(state.positionMs, state.updatedAtMs, state.isPlaying, playChanged);

    if (playChanged) {
      document.body.classList.toggle('is-playing', !!state.isPlaying);
      document.body.classList.toggle('is-paused', !state.isPlaying);
      if (elLiveBadge && state.connected) {
        elLiveBadgeText.textContent = `${state.sourceName || 'Spotify'} · ${state.isPlaying ? tr('live') : tr('paused')}`;
      }
    }

    if (!IS_WALLPAPER) {
      $('togShuffle')?.classList.toggle('is-on', !!state.shuffle);
      const repBtn = $('togRepeat');
      if (repBtn) {
        repBtn.classList.toggle('is-on', state.repeatMode && state.repeatMode !== 'None');
        repBtn.textContent = state.repeatMode === 'Track' ? tr('repeat1') : state.repeatMode === 'List' ? tr('repeatAll') : tr('repeat');
      }
      if (!isDraggingVolume && state.volumeAvailable) {
        syncVolumeUi(state.volume, state.muted);
      }
    }
  }

  function applyState(next) {
    if (!next) return;
    const trackChanged = next.trackKey && next.trackKey !== lastTrackKey;
    const lyricsChanged = next.lyricsStatus !== state.lyricsStatus
      || !!next.wordSynced !== !!state.wordSynced
      || (next.lyrics?.length || 0) !== (state.lyrics?.length || 0)
      || (next.plainLyrics || '').length !== (state.plainLyrics || '').length;
    const mvChanged = next.musicVideoUrl !== state.musicVideoUrl;

    state = { ...state, ...next };
    syncPlaybackClock(state.positionMs, state.updatedAtMs, state.isPlaying, trackChanged);
    if (trackChanged) {
      lastTrackKey = next.trackKey;
      lastLyricIdx = -2;
      lastFallbackBadgeSig = '';
      activeWordMeta = [];
      videoPalette = null;
      fluxHistory = [];
      elLaunchCard.classList.remove('is-visible');

      // Silky morph-in micro-animation on track change!
      [elDockArt, elFallbackCover, elWpArt].forEach((img) => {
        if (!img) return;
        img.classList.remove('art-morph-in');
        void img.offsetWidth;
        img.classList.add('art-morph-in');
      });
      [elDockTitle, elFallbackTitle, elWpTitle].forEach((t) => {
        if (!t) return;
        t.classList.remove('track-text-swap');
        void t.offsetWidth;
        t.classList.add('track-text-swap');
      });
    }

    document.body.classList.toggle('is-playing', !!state.isPlaying);
    document.body.classList.toggle('is-paused', !state.isPlaying);

    if (elLiveBadge) {
      elLiveBadge.classList.toggle('is-idle', !state.connected);
      elLiveBadgeText.textContent = state.connected
        ? `${state.sourceName || 'Spotify'} · ${state.isPlaying ? tr('live') : tr('paused')}`
        : (state.spotifyRunning ? tr('idle') : tr('offline'));
    }

    if (!IS_WALLPAPER) {
      elDockArt.src = state.artworkUrl || FALLBACK_ART;
      elDockTitle.textContent = state.title || tr('noTrack');
      elDockArtist.textContent = state.artist || 'Spotify';
      $('togShuffle')?.classList.toggle('is-on', !!state.shuffle);
      const repBtn = $('togRepeat');
      if (repBtn) {
        repBtn.classList.toggle('is-on', state.repeatMode && state.repeatMode !== 'None');
        repBtn.textContent = state.repeatMode === 'Track' ? tr('repeat1') : state.repeatMode === 'List' ? tr('repeatAll') : tr('repeat');
      }
      if (!isDraggingVolume && state.volumeAvailable) {
        syncVolumeUi(state.volume, state.muted);
      }
    } else {
      if (state.connected && state.title) {
        elWpTag.classList.add('has-track');
        elWpArt.src = state.artworkUrl || FALLBACK_ART;
        elWpTitle.textContent = state.title;
        elWpArtist.textContent = state.artist || '';
      } else {
        elWpTag.classList.remove('has-track');
      }
    }

    updatePaletteTargets(trackChanged);
    if (trackChanged || mvChanged || !currentVideoSrc) syncBackdropMedia();
    if (trackChanged || lyricsChanged || !state.connected) {
      updateOffsetLabel();
      updateLyricModeBadge();
      renderCenterStageContent();
    }
    if (trackChanged) renderQueueAndCoverFlow(true);
  }

  function applySettings(next, extra) {
    if (!next) return;
    const prev = { ...settings };
    const prevCustomVideo = customVideoUrl;
    const prevConnected = spotifyConnected;

    settings = { ...settings, ...next };
    if (!Array.isArray(settings.savedPlaylists)) settings.savedPlaylists = [];
    if (!settings.trackOffsets || typeof settings.trackOffsets !== 'object') settings.trackOffsets = {};
    if (!settings.lyricStyle) settings.lyricStyle = 'auto';
    if (extra) {
      if (typeof extra.customVideoUrl === 'string') customVideoUrl = extra.customVideoUrl;
      if (typeof extra.wallpaperAttachMode === 'string') wallpaperAttachMode = extra.wallpaperAttachMode;
      if (typeof extra.spotifyConnected === 'boolean') spotifyConnected = extra.spotifyConnected;
      if (typeof extra.spotifyUserName === 'string') spotifyUserName = extra.spotifyUserName;
    }

    document.body.classList.toggle('no-clock', !settings.showClock);
    document.body.classList.toggle('no-edge-glow', !settings.showEdgeGlow);
    document.body.classList.toggle('no-lyrics', !settings.showLyrics);

    // Apply live background dim & blur CSS vars
    const dimVal = typeof settings.bgDim === 'number' ? settings.bgDim : 32;
    const blurVal = typeof settings.bgBlur === 'number' ? settings.bgBlur : 1;
    document.documentElement.style.setProperty('--bg-dim', (dimVal / 100).toFixed(2));
    document.documentElement.style.setProperty('--bg-blur', blurVal + 'px');

    if (!IS_WALLPAPER) {
      elBrandChip?.classList.toggle('is-collapsed', !!settings.brandCollapsed);
      elQueuePanel.classList.toggle('is-collapsed', !settings.showQueue);
      elReopenQueue.classList.toggle('is-visible', !settings.showQueue);
      $('btnLyrics')?.classList.toggle('is-active', !!settings.showLyrics);

      const topWpBtn = $('btnTopWallpaper');
      topWpBtn?.classList.toggle('is-on', !!settings.wallpaperEnabled);
      const chkWp = $('chkWallpaper');
      if (chkWp) chkWp.checked = !!settings.wallpaperEnabled;

      $('segBackdrop')?.querySelectorAll('.seg-btn').forEach((b) => b.classList.toggle('is-selected', b.dataset.val === settings.backdropMode));
      $('segVibe')?.querySelectorAll('.seg-btn').forEach((b) => b.classList.toggle('is-selected', b.dataset.val === (settings.vibeMode || 'auto')));
      const normTheme = settings.colorTheme === 'album' ? 'theme' : (settings.colorTheme || 'theme');
      $('segTheme')?.querySelectorAll('.seg-btn').forEach((b) => b.classList.toggle('is-selected', b.dataset.val === normTheme));
      $('segLyricStyle')?.querySelectorAll('.seg-btn').forEach((b) => b.classList.toggle('is-selected', b.dataset.val === (settings.lyricStyle || 'auto')));
      updateLyricModeBadge();

      updateOffsetLabel();
      if ($('bgDimSlider') && document.activeElement !== $('bgDimSlider')) {
        $('bgDimSlider').value = dimVal;
        $('bgDimVal').textContent = dimVal + '%';
      }
      if ($('bgBlurSlider') && document.activeElement !== $('bgBlurSlider')) {
        $('bgBlurSlider').value = blurVal;
        $('bgBlurVal').textContent = blurVal + 'px';
      }

      $('togLyrics')?.classList.toggle('is-on', !!settings.showLyrics);
      $('togEdgeGlow')?.classList.toggle('is-on', !!settings.showEdgeGlow);
      $('togClock')?.classList.toggle('is-on', !!settings.showClock);
      $('tog24h')?.classList.toggle('is-on', !!settings.clock24Hour);
      $('togAutostart')?.classList.toggle('is-on', !!settings.startWithWindows);

      elSourcePopover?.querySelectorAll('.source-row').forEach((r) => {
        r.classList.toggle('is-selected', r.dataset.source === (settings.sourceFilter || 'spotify'));
      });

      if ($('connectFormRow')) $('connectFormRow').hidden = spotifyConnected;
      if ($('connectLinkedRow')) $('connectLinkedRow').hidden = !spotifyConnected;
      if ($('connectStatusText')) $('connectStatusText').textContent = tr('connectedAs')(spotifyUserName || 'Spotify');
      if ($('btnConnectSpotify')) $('btnConnectSpotify').textContent = tr('connectBtn');
      if ($('btnDisconnectSpotify')) $('btnDisconnectSpotify').textContent = tr('disconnectBtn');
      if ($('spotifyClientIdInput') && !spotifyConnected && settings.spotifyClientId && document.activeElement !== $('spotifyClientIdInput')) {
        $('spotifyClientIdInput').value = settings.spotifyClientId;
      }

      applyLanguage();
    }

    // SURGICAL DIFFING: NEVER reset lyrics, clock, backdrop, or queue when an unrelated setting (like showQueue!) toggles!
    if (prev.clock24Hour !== settings.clock24Hour) {
      lastClockStr = '';
      updateClock();
    }
    if (prev.colorTheme !== settings.colorTheme || prev.vibeMode !== settings.vibeMode) {
      updatePaletteTargets(true);
    }
    if (prev.backdropMode !== settings.backdropMode || prevCustomVideo !== customVideoUrl) {
      syncBackdropMedia();
    }
    if (prev.showLyrics !== settings.showLyrics || prev.lyricStyle !== settings.lyricStyle) {
      renderCenterStageContent();
    }
    const nextQueueSig = (settings.recentTracks || []).map((r) => r.key).join(',');
    if (nextQueueSig !== lastQueueSig || elQueueList.children.length === 0) {
      lastQueueSig = nextQueueSig;
      renderQueueAndCoverFlow();
    } else if (prev.showQueue !== settings.showQueue && settings.showQueue) {
      updateQueueWheelPadding();
      requestAnimationFrame(() => updateQueueWheelTransforms());
    }

    if (!IS_WALLPAPER) {
      if (spotifyConnected && !prevConnected && playlistsLoadedOnce) {
        fetchBrowsePlaylists(activeMood);
      }
      if (activePopover === 'search' && hubTab === 'library' && !currentDetail) {
        renderLibraryTab();
      }
      if (currentDetail && elBtnDetailSave && !elBtnDetailSave.hidden) {
        elBtnDetailSave.textContent = isPlaylistSaved(currentDetail) ? tr('savedBtn') : tr('saveBtn');
      }
    }
  }

  if (host) {
    host.addEventListener('message', (ev) => {
      const msg = ev.data;
      if (!msg || typeof msg !== 'object') return;
      if (msg.type === 'tick') {
        applyTick(msg.data);
        if (IS_WALLPAPER && wallpaperThrottled) tickPlaybackAndLyrics();
        else ensureRafRunning();
      } else if (msg.type === 'state') {
        applyState(msg.data);
        if (IS_WALLPAPER && wallpaperThrottled) tickPlaybackAndLyrics();
        else ensureRafRunning();
      } else if (msg.type === 'settings') applySettings(msg.data, msg);
      else if (msg.type === 'audio') {
        audioTarget.bass = msg.bass || 0;
        audioTarget.mid = msg.mid || 0;
        audioTarget.treble = msg.treble || 0;
        audioTarget.energy = msg.energy || 0;
        audioTarget.flux = msg.flux || 0;
        if (Array.isArray(msg.bands)) audioTarget.bands = msg.bands;
      } else if (msg.type === 'searchResults') {
        renderSearchResults(msg.reqId, msg.data);
      } else if (msg.type === 'playlistsData') {
        if (!msg.reqId || Number(msg.reqId) === browseSeq) {
          playlistsLoading = false;
          if (Array.isArray(msg.featured)) featuredPlaylists = msg.featured;
          if (Array.isArray(msg.spotifyPlaylists)) spotifyUserPlaylists = msg.spotifyPlaylists;
          if (activePopover === 'search' && !currentDetail) renderHubView();
        }
      } else if (msg.type === 'playlistDetail') {
        handlePlaylistDetailMessage(msg.reqId, msg.data);
      } else if (msg.type === 'playTrackResult') {
        if (msg.ok || msg.reason === 'busy') {
          if (msg.ok) elLaunchCard.classList.remove('is-visible');
        } else if (!IS_WALLPAPER) {
          if (msg.reason === 'premium_required') {
            elLaunchCard.classList.remove('is-visible');
            showHudToast(tr('premiumReq'));
          } else if (msg.reason === 'no_device') {
            elLaunchCard.classList.remove('is-visible');
            showHudToast(tr('noDevice'));
          } else {
            // Clean interactive card options instead of cryptic error toast — ZERO forced Spotify popup!
            if (elLaunchSpinner) elLaunchSpinner.hidden = true;
            if (elLaunchStatus) elLaunchStatus.textContent = tr('notInQueueHint');
            if ($('btnLaunchOpenSpotify')) $('btnLaunchOpenSpotify').textContent = tr('openInSpotifyBtn');
            if ($('btnLaunchSetupSync')) $('btnLaunchSetupSync').textContent = tr('setupSyncBtn');
            if (elLaunchActions) elLaunchActions.hidden = false;
            clearTimeout(launchToastTimer);
            launchToastTimer = setTimeout(() => elLaunchCard.classList.remove('is-visible'), 6500);
          }
        }
      } else if (msg.type === 'spotifyConnectResult' && !IS_WALLPAPER) {
        showHudToast(msg.ok ? tr('connectSuccess')(msg.info || 'Spotify') : tr('connectFailed'));
      } else if (msg.type === 'livePalette' && IS_WALLPAPER) {
        if (msg.primary) document.documentElement.style.setProperty('--aura-primary', msg.primary);
        if (msg.secondary) document.documentElement.style.setProperty('--aura-secondary', msg.secondary);
        if (msg.accent) document.documentElement.style.setProperty('--aura-accent', msg.accent);
        const p = hexToRgb(msg.primary), s = hexToRgb(msg.secondary), a = hexToRgb(msg.accent);
        targetOrbColors = [s, p, a, mixRgb({ r: 10, g: 10, b: 12 }, s, 0.65)];
      } else if (msg.type === 'mvCached') {
        if (msg.trackKey === state.trackKey && msg.url) {
          state.musicVideoUrl = msg.url;
          syncBackdropMedia();
        }
      } else if (msg.type === 'suspendBackdrop') {
        if (elVideo && !elVideo.paused) elVideo.pause();
      } else if (msg.type === 'perfMode' && IS_WALLPAPER) {
        const nextThrottled = !!msg.throttled;
        if (nextThrottled !== wallpaperThrottled) {
          wallpaperThrottled = nextThrottled;
          document.body.classList.toggle('is-throttled', wallpaperThrottled);
          if (wallpaperThrottled) {
            if (elVideo && !elVideo.paused) elVideo.pause();
          } else {
            ensureRafRunning();
            videoLastProgressAt = performance.now();
            videoStallRetries = 0;
            if (desiredVideoSrc && desiredVideoSrc !== currentVideoSrc) {
              activateVideoSource(desiredVideoSrc);
            } else if (currentVideoSrc && elVideo && elVideo.paused) {
              elVideo.play().catch(() => {});
            }
          }
        }
      }
    });
    post({ type: 'ready' });
  } else {
    // Rich standalone browser QA preview
    const qa = location.hash.replace('#', '');
    const isMonoQa = qa === 'mono';

    const monoBg = 'data:image/svg+xml;utf8,' + encodeURIComponent(
      '<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 1200 720">' +
      '<defs>' +
      '<radialGradient id="m1" cx="35%" cy="35%" r="65%"><stop offset="0%" stop-color="#3c3d42"/><stop offset="55%" stop-color="#18181b"/><stop offset="100%" stop-color="#08080a"/></radialGradient>' +
      '<radialGradient id="m2" cx="72%" cy="62%" r="55%"><stop offset="0%" stop-color="#7c7e85" stop-opacity="0.38"/><stop offset="100%" stop-color="#08080a" stop-opacity="0"/></radialGradient>' +
      '</defs>' +
      '<rect width="1200" height="720" fill="url(#m1)"/><rect width="1200" height="720" fill="url(#m2)"/>' +
      '<circle cx="600" cy="360" r="230" fill="none" stroke="#d4d6dc" stroke-opacity="0.16" stroke-width="2"/>' +
      '<path d="M0 540 Q320 440 640 510 T1200 480 L1200 720 L0 720 Z" fill="#101013" fill-opacity="0.82"/></svg>'
    );

    const demoBg = 'data:image/svg+xml;utf8,' + encodeURIComponent(
      '<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 1200 720">' +
      '<defs>' +
      '<radialGradient id="a" cx="28%" cy="32%" r="65%"><stop offset="0%" stop-color="#3b6ef6"/><stop offset="55%" stop-color="#15264f"/><stop offset="100%" stop-color="#070b14"/></radialGradient>' +
      '<radialGradient id="b" cx="76%" cy="66%" r="55%"><stop offset="0%" stop-color="#8ab4ff" stop-opacity="0.72"/><stop offset="100%" stop-color="#070b14" stop-opacity="0"/></radialGradient>' +
      '</defs>' +
      '<rect width="1200" height="720" fill="url(#a)"/><rect width="1200" height="720" fill="url(#b)"/>' +
      '<circle cx="600" cy="360" r="240" fill="none" stroke="#a9c8ff" stroke-opacity="0.22" stroke-width="2"/>' +
      '<circle cx="600" cy="360" r="150" fill="#7498f4" fill-opacity="0.16"/>' +
      '<path d="M0 540 Q300 420 600 500 T1200 470 L1200 720 L0 720 Z" fill="#0d1a38" fill-opacity="0.75"/></svg>'
    );

    applySettings({ ...settings, vibeMode: 'groove', colorTheme: 'theme', language: 'en', wallpaperEnabled: isMonoQa }, {});
    applyState({
      connected: true,
      spotifyRunning: true,
      isPlaying: true,
      sourceName: 'Spotify',
      trackKey: isMonoQa ? 'preview_mono' : 'preview_v2',
      title: isMonoQa ? 'Autobahn Nights - Slowed' : 'Strangers - Slowed',
      artist: isMonoQa ? 'akiaura' : 'HAIX',
      album: isMonoQa ? 'Autobahn Nights' : 'Strangers',
      artworkUrl: isMonoQa ? monoBg : demoBg,
      positionMs: 42300,
      durationMs: 256000,
      updatedAtMs: Date.now(),
      palette: isMonoQa
        ? { primary: '#b4b6bc', secondary: '#18181b', accent: '#e4e6ec' }
        : { primary: '#6390f7', secondary: '#14244a', accent: '#b8d4ff' },
      lyricsStatus: 'synced',
      lyrics: isMonoQa
        ? [
            { timeMs: 36000, text: 'Midnight shadows on the highway' },
            { timeMs: 41000, text: 'Drop a gear and disappear' },
            { timeMs: 45500, text: 'Static fading in the rearview mirror' }
          ]
        : [
            { timeMs: 36000, text: 'This is all I care about' },
            { timeMs: 41000, text: 'I\'m trapped inside those memories' },
            { timeMs: 45500, text: 'I want to forget' }
          ]
    });

    if (qa === 'wheel-mid') {
      setTimeout(() => setWheelInstant(2), 60);
    } else if (qa === 'collapsed') {
      applySettings({ ...settings, brandCollapsed: true, wallpaperEnabled: true, colorTheme: 'theme' }, {});
      applyState({ ...state, palette: { primary: '#9d74f4', secondary: '#26184a', accent: '#dbb8ff' } });
    } else if (qa === 'coverflow') setCoverFlowOpen(true);
    else if (qa === 'studio') togglePopover('studio');
    else if (qa === 'instrumental') {
      applySettings({ ...settings, showLyrics: true, colorTheme: 'theme', language: 'en', wallpaperEnabled: true }, {});
      applyState({
        ...state,
        trackKey: 'preview_inst',
        title: 'Black n White - Slowed',
        artist: 'akiaura',
        artworkUrl: monoBg,
        palette: { primary: '#b4b6bc', secondary: '#18181b', accent: '#e4e6ec' },
        lyricsStatus: 'instrumental',
        lyrics: [],
        plainLyrics: ''
      });
      showHudToast('Lyrics: Shown');
    } else if (qa === 'plain') {
      applySettings({ ...settings, showLyrics: true, colorTheme: 'theme', language: 'en', wallpaperEnabled: true }, {});
      applyState({
        ...state,
        trackKey: 'preview_plain',
        title: 'vanguard - Slowed',
        artist: 'rivoices',
        artworkUrl: monoBg,
        palette: { primary: '#b4b6bc', secondary: '#18181b', accent: '#e4e6ec' },
        lyricsStatus: 'plain',
        lyrics: [],
        plainLyrics: 'Midnight neon fades away\nDrifting down the quiet lane\nEchoes calling through the static\nHolding onto every frame\nShadows stretch across the glass\nWatch the silver hours pass'
      });
    } else if (qa === 'lyrics-off') {
      applySettings({ ...settings, showLyrics: false, colorTheme: 'theme', language: 'en' }, {});
      applyState({ ...state, artworkUrl: monoBg, palette: { primary: '#b4b6bc', secondary: '#18181b', accent: '#e4e6ec' } });
    } else if (qa === 'word-sync') {
      applySettings({ ...settings, showLyrics: true, lyricStyle: 'auto', colorTheme: 'theme', language: 'en', wallpaperEnabled: true }, {});
      applyState({
        ...state,
        trackKey: 'qa_duvet_ws',
        title: 'Duvet',
        artist: 'bôa',
        artworkUrl: monoBg,
        positionMs: 3800,
        durationMs: 203000,
        updatedAtMs: Date.now(),
        palette: { primary: '#b4b6bc', secondary: '#18181b', accent: '#e4e6ec' },
        lyricsStatus: 'synced',
        wordSynced: true,
        lyricsSource: 'ttml',
        lyrics: [
          {
            timeMs: 1258, endMs: 5448, text: "And you don't seem to understand",
            words: [
              { startMs: 1258, endMs: 1601, text: 'And', spaceAfter: true },
              { startMs: 1601, endMs: 1835, text: 'you', spaceAfter: true },
              { startMs: 1835, endMs: 2105, text: "don't", spaceAfter: true },
              { startMs: 2105, endMs: 2417, text: 'seem', spaceAfter: true },
              { startMs: 2417, endMs: 2723, text: 'to', spaceAfter: true },
              { startMs: 2723, endMs: 3587, text: 'under', spaceAfter: false },
              { startMs: 3587, endMs: 5448, text: 'stand', spaceAfter: false }
            ]
          },
          { timeMs: 6169, endMs: 10766, text: 'A shame you seemed an honest man' }
        ]
      });
    } else if (qa === 'krc-vpop') {
      applySettings({ ...settings, showLyrics: true, lyricStyle: 'auto', colorTheme: 'theme', language: 'en', wallpaperEnabled: true }, {});
      applyState({
        ...state,
        trackKey: 'qa_khongbuong_krc',
        title: 'Không Buông',
        artist: 'Hngle',
        artworkUrl: monoBg,
        positionMs: 4120,
        durationMs: 174866,
        updatedAtMs: Date.now(),
        palette: { primary: '#c87278', secondary: '#241013', accent: '#ff9ca2' },
        lyricsStatus: 'synced',
        wordSynced: true,
        lyricsSource: 'krc',
        lyrics: [
          {
            timeMs: 2808, endMs: 6392, text: 'Anh nhớ từng phút yên bình tay nắm tay',
            words: [
              { startMs: 2808, endMs: 3048, text: 'Anh', spaceAfter: true },
              { startMs: 3048, endMs: 3280, text: 'nhớ', spaceAfter: true },
              { startMs: 3280, endMs: 3528, text: 'từng', spaceAfter: true },
              { startMs: 3528, endMs: 3944, text: 'phút', spaceAfter: true },
              { startMs: 3944, endMs: 4368, text: 'yên', spaceAfter: true },
              { startMs: 4368, endMs: 4760, text: 'bình', spaceAfter: true },
              { startMs: 4760, endMs: 5072, text: 'tay', spaceAfter: true },
              { startMs: 5072, endMs: 5464, text: 'nắm', spaceAfter: true },
              { startMs: 5464, endMs: 6024, text: 'tay', spaceAfter: false }
            ]
          },
          { timeMs: 6500, endMs: 10200, text: 'Cùng nhau mãi mãi chẳng rời xa' }
        ]
      });
    } else if (qa === 'line-glow' || qa === 'vocal-fallback') {
      applySettings({ ...settings, showLyrics: true, lyricStyle: qa === 'line-glow' ? 'line' : 'auto', colorTheme: 'theme', language: 'en', wallpaperEnabled: true }, {});
      applyState({
        ...state,
        trackKey: 'qa_khongbuong_lg',
        title: 'Không Buông',
        artist: 'Hngle',
        artworkUrl: monoBg,
        positionMs: 74000,
        durationMs: 174866,
        updatedAtMs: Date.now(),
        palette: { primary: '#c87278', secondary: '#241013', accent: '#ff9ca2' },
        lyricsStatus: 'synced',
        wordSynced: false,
        lyricsSource: 'lrclib',
        lyrics: [
          { timeMs: 68500, text: 'Cùng nhau mãi mãi chẳng rời xa' },
          { timeMs: 72400, text: 'Và môi hôn vẫn để lại đó bao ngọt ngào xưa' },
          { timeMs: 77200, text: 'Giờ thì đã quá trễ rồi' }
        ]
      });
    } else if (qa === 'hub-loading') {
      applySettings({ ...settings, colorTheme: 'theme', language: 'en', wallpaperEnabled: true }, {});
      applyState({ ...state, artworkUrl: monoBg, palette: { primary: '#d47482', secondary: '#241014', accent: '#f6a8b2' } });
      playlistsLoadedOnce = true;
      playlistsLoading = true;
      featuredPlaylists = [];
      openSearchHub('playlists', false);
    } else if (qa === 'hub-playlists' || qa === 'hub-search' || qa === 'hub-detail' || qa === 'hub-library') {
      const samplePlaylists = [
        { id: 'pl_1', title: 'Phonk Slowed & Reverb', creator: 'Aura Mix', artworkUrl: makeGradientArt('PS', { primary: '#6b7280', secondary: '#111115', accent: '#e5e7eb' }), trackCount: 48, source: 'deezer', spotifyUri: '' },
        { id: 'pl_2', title: 'Midnight Highway Drive', creator: 'GiaHuy Vibes', artworkUrl: makeGradientArt('MH', { primary: '#3b82f6', secondary: '#0f172a', accent: '#93c5fd' }), trackCount: 32, source: 'deezer', spotifyUri: '' },
        { id: 'pl_3', title: 'Dark Ambient Slowed', creator: 'Obsidian Radio', artworkUrl: makeGradientArt('DA', { primary: '#52525b', secondary: '#09090b', accent: '#d4d4d8' }), trackCount: 25, source: 'deezer', spotifyUri: '' },
        { id: 'pl_4', title: 'Chill V-Pop Night', creator: 'Saigon Late', artworkUrl: makeGradientArt('VP', { primary: '#8b5cf6', secondary: '#1e1b4b', accent: '#c4b5fd' }), trackCount: 40, source: 'deezer', spotifyUri: '' }
      ];
      const sampleTracks = [
        { title: 'Sleepwalker (Slowed)', artist: 'akiaura, LONOWN', album: 'Sleepwalker', artworkUrl: makeGradientArt('SW', { primary: '#52525b', secondary: '#18181b', accent: '#e4e4e7' }), durationMs: 214000, spotifyUri: '' },
        { title: 'Black n White - Slowed', artist: 'akiaura', album: 'Black n White', artworkUrl: makeGradientArt('BW', { primary: '#3f3f46', secondary: '#09090b', accent: '#d4d4d8' }), durationMs: 213000, spotifyUri: '' },
        { title: 'Ocean - Slowed', artist: 'perfevct', album: 'Ocean', artworkUrl: makeGradientArt('OC', { primary: '#2563eb', secondary: '#0f172a', accent: '#93c5fd' }), durationMs: 182000, spotifyUri: '' },
        { title: 'Starly & Jessie - Mashup', artist: 'LONOWN', album: 'Single', artworkUrl: makeGradientArt('SJ', { primary: '#71717a', secondary: '#18181b', accent: '#f4f4f5' }), durationMs: 318000, spotifyUri: '' },
        { title: 'Silk Road', artist: 'akiaura', album: 'Destruction Age', artworkUrl: makeGradientArt('SR', { primary: '#6366f1', secondary: '#1e1b4b', accent: '#c7d2fe' }), durationMs: 196000, spotifyUri: '' }
      ];
      featuredPlaylists = samplePlaylists;
      playlistsLoadedOnce = true;
      playlistsLoading = false;
      applySettings({
        ...settings,
        colorTheme: 'theme',
        language: 'en',
        wallpaperEnabled: true,
        savedPlaylists: [
          { id: 'sv_1', title: 'My Night Chill', creator: 'Saved Spotify Playlist', artworkUrl: makeGradientArt('NC', { primary: '#475569', secondary: '#0f172a', accent: '#cbd5e1' }), trackCount: 0, source: 'saved', spotifyUri: '' }
        ]
      }, {});
      applyState({ ...state, artworkUrl: monoBg, palette: { primary: '#b4b6bc', secondary: '#18181b', accent: '#e4e6ec' } });

      if (qa === 'hub-playlists') {
        openSearchHub('playlists', false);
      } else if (qa === 'hub-search') {
        openSearchHub('all', false);
        elSearchInput.value = 'akiaura';
        elBtnClearSearch.hidden = false;
        renderSearchResults(0, {
          tracks: sampleTracks,
          artists: [
            { id: '13526671', name: 'akiaura', imageUrl: makeGradientArt('AK', { primary: '#52525b', secondary: '#18181b', accent: '#e4e4e7' }) },
            { id: '13526672', name: 'LONOWN', imageUrl: makeGradientArt('LN', { primary: '#3f3f46', secondary: '#09090b', accent: '#d4d4d8' }) }
          ],
          playlists: samplePlaylists
        });
      } else if (qa === 'hub-detail') {
        openSearchHub('playlists', false);
        const det = { ...samplePlaylists[0], tracks: sampleTracks };
        loadPlaylistIntoWheel(det, false);
        handlePlaylistDetailMessage(0, det);
      } else if (qa === 'hub-library') {
        openSearchHub('library', false);
      }
    }

    setInterval(() => {
      const s = 0.32 + Math.abs(Math.sin(Date.now() * 0.005)) * 0.52;
      audioTarget.bass = s;
      audioTarget.energy = s * 0.85;
      audioTarget.mid = s * 0.7;
      audioTarget.flux = Math.abs(Math.sin(Date.now() * 0.009)) * 0.48;
      audioTarget.bands = audioTarget.bands.map((_, i) => Math.max(0.15, Math.abs(Math.sin(Date.now() * 0.007 + i * 0.5)) * 0.9));
    }, 60);
  }
})();
