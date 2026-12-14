(() => {
  'use strict';

  const host = window.chrome && window.chrome.webview;
  const post = (msg) => {
    try { host && host.postMessage(msg); } catch {}
  };

  const $ = (id) => document.getElementById(id);
  const elCard = $('miniCard');
  const elAmbient1 = $('miniAmbient');
  const elAmbient2 = $('miniAmbient2');
  const elArt = $('miniArt');
  const elLiveBadge = $('miniLiveBadge');
  const elTitleBox = $('titleBox');
  const elTitle = $('miniTitle');
  const elSubBox = $('subBox');
  const elSub = $('miniSub');
  const elProgress = $('miniProgress');
  const elProgressFill = $('miniProgressFill');
  const elProgressComet = $('miniProgressComet');
  const elElapsed = $('miniElapsed');
  const elDuration = $('miniDuration');
  const elDrawer = $('miniDrawer');
  const elVol = $('miniVol');
  const elVolNum = $('miniVolNum');
  const elBtnPin = $('btnPin');
  const elBtnDrawer = $('btnDrawer');
  const elBtnWallpaper = $('btnWallpaper');
  const elBtnWallpaperText = $('btnWallpaperText');
  const elBtnSnapCornerText = $('btnSnapCornerText');

  const artEqBars = Array.from(document.querySelectorAll('#miniArtEq i'));
  const waveInlineBars = Array.from(document.querySelectorAll('#miniWaveInline i'));

  const FALLBACK_ART = 'data:image/svg+xml;utf8,' + encodeURIComponent(
    '<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 160 160">' +
    '<defs><linearGradient id="g" x1="0" y1="0" x2="1" y2="1"><stop offset="0%" stop-color="#2c2d33"/><stop offset="100%" stop-color="#101014"/></linearGradient></defs>' +
    '<rect width="160" height="160" fill="url(#g)"/>' +
    '<circle cx="80" cy="80" r="34" fill="none" stroke="#d4d6dc" stroke-opacity="0.34" stroke-width="2.5"/>' +
    '<circle cx="80" cy="80" r="9" fill="#d4d6dc" fill-opacity="0.54"/></svg>'
  );

  let state = {
    connected: false,
    isPlaying: false,
    title: '',
    artist: '',
    artworkUrl: '',
    positionMs: 0,
    durationMs: 0,
    updatedAtMs: Date.now(),
    volume: 100,
    muted: false,
    volumeAvailable: false,
    palette: { primary: '#a6a9b2', secondary: '#191a1e', accent: '#e0e2e8' },
    lyricsStatus: 'none',
    lyrics: []
  };

  let settings = { miniAlwaysOnTop: true, wallpaperEnabled: false, lyricOffsetMs: 0, colorTheme: 'theme', vibeMode: 'auto', showLyrics: true, language: 'en' };
  const isVi = () => settings.language === 'vi';
  const COMPACT_H = 118;
  const EXPANDED_H = 176;
  let drawerOpen = false;
  let drawerPinned = false;
  let hoverOpenTimer = 0;
  let hoverCloseTimer = 0;
  let closeHideTimer = 0;
  let pointerInsideCard = false;
  let lastTrackSkipMs = 0;
  let lastSubText = '';
  let lastLyricIdx = -2;
  let lastTitleText = '';
  let lastArtSrc = '';
  let liveOverridePalette = null;
  let volToastUntil = 0;
  let volToastText = '';
  let miniFluxHist = [];
  let clockAnchorPosMs = 0;
  let clockAnchorPerfMs = performance.now();
  let clockIsPlaying = false;
  let isSeeking = false;
  let seekPreviewMs = 0;
  let seekSettleUntil = 0;
  let lastElapsedStr = '';
  let lastDurStr = '';
  let lastProgRatio = -1;
  let lastBassApplied = -1;
  let lastEnergyApplied = -1;
  let lastMiniEqMs = 0;
  let miniRafId = 0;
  let miniTimerId = 0;
  let isDraggingMiniVol = false;

  function syncMiniVolUi(vol, muted) {
    const clamped = Math.max(0, Math.min(200, Math.round(Number(vol) || 0)));
    const eff = muted ? 0 : clamped;
    const isBoost = eff > 100;
    elVol.value = eff;
    elVol.style.setProperty('--vol-pct', (eff / 2).toFixed(1) + '%');
    elVol.classList.toggle('is-boost', isBoost);
    elVolNum.textContent = eff + '%';
    elVolNum.classList.toggle('is-boost', isBoost);
    $('btnMute')?.classList.toggle('is-muted', !!muted || eff === 0);
    $('btnVolUp')?.classList.toggle('is-boost', isBoost);
  }
  syncMiniVolUi(100, false);
  elVolNum.addEventListener('dblclick', () => {
    state.volume = 100;
    state.muted = false;
    syncMiniVolUi(100, false);
    post({ type: 'setVolume', volume: 100 });
  });

  function syncMiniClock(posMs, updatedAtMs, isPlaying, forceSnap) {
    if (isSeeking) return;
    const nowPerf = performance.now();
    const transit = (isPlaying && updatedAtMs) ? Math.max(0, Math.min(45, Date.now() - updatedAtMs)) : 0;
    const incoming = Math.max(0, (posMs || 0) + transit);

    // During post-seek settle window, NEVER let a stale pre-seek SMTC tick snap the clock backwards!
    if (!forceSnap && nowPerf < seekSettleUntil) {
      const estSeek = getPosMs();
      if (Math.abs(incoming - estSeek) > 1400) return;
      // Spotify caught up to seek target -> lock tightly right away!
      seekSettleUntil = 0;
      clockAnchorPosMs = incoming;
      clockAnchorPerfMs = nowPerf;
      clockIsPlaying = !!isPlaying;
      return;
    }

    if (forceSnap || clockIsPlaying !== !!isPlaying) {
      clockAnchorPosMs = incoming;
      clockAnchorPerfMs = nowPerf;
      clockIsPlaying = !!isPlaying;
      return;
    }
    const est = getPosMs();
    const diff = incoming - est;
    if (Math.abs(diff) > 150) {
      clockAnchorPosMs = incoming;
      clockAnchorPerfMs = nowPerf;
    } else if (Math.abs(diff) > 12) {
      clockAnchorPosMs = est + diff * 0.48;
      clockAnchorPerfMs = nowPerf;
    }
  }

  // Live audio reactive state
  let audioTarget = { bass: 0, energy: 0, flux: 0, bands: new Array(16).fill(0) };
  let audioSmooth = { bass: 0, energy: 0, flux: 0, bands: new Array(16).fill(0) };

  function getMiniVibeTier() {
    if (settings.vibeMode === 'chill') return 'chill';
    if (settings.vibeMode === 'groove') return 'groove';
    if (settings.vibeMode === 'rock') return 'rock';
    let avg = 0;
    for (const v of miniFluxHist) avg += v;
    avg = miniFluxHist.length ? avg / miniFluxHist.length : 0;
    if (avg >= 0.56) return 'rock';
    if (avg >= 0.30) return 'groove';
    return 'chill';
  }

  function applyAdaptiveMiniPalette() {
    const mode = settings.colorTheme || 'theme';
    let p = '#a6a9b2', s = '#191a1e', a = '#e0e2e8';
    if (mode === 'navy') {
      p = '#7498f4'; s = '#162445'; a = '#a9c8ff';
    } else if (mode === 'vibe') {
      const t = getMiniVibeTier();
      if (t === 'rock') { p = '#f45876'; s = '#3b1526'; a = '#ffb09e'; }
      else if (t === 'groove') { p = '#8a7efc'; s = '#211c52'; a = '#c6b8ff'; }
      else { p = '#4eb0f4'; s = '#122f4d'; a = '#9ee6ff'; }
    } else if (liveOverridePalette) {
      p = liveOverridePalette.primary || p;
      s = liveOverridePalette.secondary || s;
      a = liveOverridePalette.accent || a;
    } else if (state.palette) {
      p = state.palette.primary || p;
      s = state.palette.secondary || s;
      a = state.palette.accent || a;
    }
    document.documentElement.style.setProperty('--aura', p);
    document.documentElement.style.setProperty('--aura-secondary', s);
    document.documentElement.style.setProperty('--aura-accent', a);
  }

  function formatTime(ms) {
    const s = Math.max(0, Math.floor((ms || 0) / 1000));
    const m = Math.floor(s / 60);
    const r = s % 60;
    return `${m}:${r < 10 ? '0' : ''}${r}`;
  }

  function getPosMs() {
    if (isSeeking) return seekPreviewMs;
    let pos = clockAnchorPosMs;
    if (clockIsPlaying) {
      pos += Math.max(0, performance.now() - clockAnchorPerfMs);
    }
    if (state.durationMs > 0 && pos > state.durationMs) pos = state.durationMs;
    return pos;
  }

  function updateMiniLyric(pos, forceShow) {
    if (Date.now() < volToastUntil && volToastText) {
      setSubTextAnimated(volToastText, true);
      return;
    }
    const hasSynced = settings.showLyrics !== false
      && (state.isPlaying || isSeeking || forceShow)
      && state.lyricsStatus === 'synced'
      && Array.isArray(state.lyrics)
      && state.lyrics.length > 0;

    if (!hasSynced) {
      lastLyricIdx = -2;
      setSubTextAnimated(state.artist || (state.connected ? 'Spotify' : 'Spotify Desktop'), false);
      return;
    }

    const perTrackOff = (state.trackKey && settings.trackOffsets && typeof settings.trackOffsets[state.trackKey] === 'number')
      ? settings.trackOffsets[state.trackKey]
      : (typeof settings.lyricOffsetMs === 'number' ? settings.lyricOffsetMs : 0);
    const vocalLeadMs = state.wordSynced ? 75 : 20;
    const effPos = Math.max(0, pos + perTrackOff + vocalLeadMs);

    const lines = state.lyrics;
    let idx = -1;
    for (let i = 0; i < lines.length; i++) {
      if (lines[i].timeMs <= effPos) idx = i;
      else break;
    }
    // Exact Stage-parity pre-cue so lines open crisply right on vocal onset (zero late lag!)
    if (!isSeeking && idx + 1 < lines.length) {
      const nextLn = lines[idx + 1];
      const prevEnd = idx >= 0 ? (lines[idx].endMs || 0) : 0;
      const prevFinished = idx < 0 || (prevEnd > 0 && prevEnd <= effPos) || (nextLn.timeMs - lines[idx].timeMs > 2200);
      const preCueMs = prevFinished ? 140 : 50;
      if (nextLn.timeMs <= effPos + preCueMs) idx = idx + 1;
    }

    if (idx < 0) {
      lastLyricIdx = -1;
      setSubTextAnimated(state.artist || 'Spotify', false);
      return;
    }

    // Clear stale finished line during long instrumental breaks (matches Stage interlude behavior!)
    const curLn = lines[idx];
    const nxtLn = idx + 1 < lines.length ? lines[idx + 1] : null;
    const isInterlude = curLn.endMs > curLn.timeMs
      && effPos > curLn.endMs + 2200
      && (!nxtLn || nxtLn.timeMs - effPos > 2500);
    if (isInterlude) {
      lastLyricIdx = -1;
      setSubTextAnimated(state.artist || 'Spotify', false);
      return;
    }

    const txt = (curLn.text || '').trim();
    if (idx !== lastLyricIdx || txt !== lastSubText) {
      lastLyricIdx = idx;
      if (txt) setSubTextAnimated(txt, true);
      else setSubTextAnimated(state.artist || 'Spotify', false);
    }
  }

  // Smooth ping-pong marquee activator whenever text overflows its container
  function refreshMarquee(box, track) {
    track.classList.remove('is-marquee');
    box.classList.remove('is-scrolling');
    track.style.removeProperty('--mq-dist');
    track.style.removeProperty('--mq-dur');

    const overflow = Math.ceil(track.scrollWidth - box.clientWidth);
    if (overflow > 6) {
      const dist = overflow + 14;
      const dur = Math.max(5.5, Math.min(16, dist / 24 + 2.6));
      track.style.setProperty('--mq-dist', dist + 'px');
      track.style.setProperty('--mq-dur', dur.toFixed(1) + 's');
      box.classList.add('is-scrolling');
      void track.offsetWidth;
      track.classList.add('is-marquee');
    }
  }

  function setSubTextAnimated(text, isLyric) {
    if (text === lastSubText && elSub.classList.contains('is-lyric') === isLyric) return;
    lastSubText = text;
    elSub.textContent = text;
    elSub.classList.toggle('is-lyric', isLyric);
    elSub.classList.remove('is-swapping');
    void elSub.offsetWidth;
    elSub.classList.add('is-swapping');
    refreshMarquee(elSubBox, elSub);
  }

  function applyMiniProgress(ratio) {
    const clamped = Math.max(0, Math.min(1, ratio || 0));
    if (Math.abs(clamped - lastProgRatio) < 0.0008) return;
    lastProgRatio = clamped;
    elProgressFill.style.transform = `scaleX(${clamped.toFixed(4)})`;
    if (elProgressComet) {
      elProgressComet.style.transform = `translate3d(${((clamped - 1) * 100).toFixed(2)}%, 0, 0)`;
    }
  }

  function ensureMiniRaf() {
    if (!miniRafId && !miniTimerId && !document.hidden) {
      miniRafId = requestAnimationFrame(tick);
    }
  }

  function tick(now) {
    miniRafId = 0;
    if (document.hidden) return;
    const pos = getPosMs();
    const dur = state.durationMs || 0;
    applyMiniProgress(dur > 0 ? (pos / dur) : 0);
    const eStr = formatTime(pos);
    const dStr = formatTime(dur);
    if (eStr !== lastElapsedStr) { lastElapsedStr = eStr; elElapsed.textContent = eStr; }
    if (dStr !== lastDurStr) { lastDurStr = dStr; elDuration.textContent = dStr; }

    // Smooth audio levels (delta-gated CSS vars so idle state never restyles the card 60x/sec!)
    audioSmooth.bass += (audioTarget.bass - audioSmooth.bass) * 0.28;
    audioSmooth.energy += (audioTarget.energy - audioSmooth.energy) * 0.26;
    for (let i = 0; i < 16; i++) {
      audioSmooth.bands[i] += ((audioTarget.bands[i] || 0) - audioSmooth.bands[i]) * 0.34;
    }

    if (Math.abs(audioSmooth.bass - lastBassApplied) > 0.008 || Math.abs(audioSmooth.energy - lastEnergyApplied) > 0.008) {
      lastBassApplied = audioSmooth.bass;
      lastEnergyApplied = audioSmooth.energy;
      elCard.style.setProperty('--bass', audioSmooth.bass.toFixed(3));
      elCard.style.setProperty('--energy', audioSmooth.energy.toFixed(3));
    }

    // Paced 30fps ambient orb drift (zero 180Hz CSS keyframe wakes!)
    if (elAmbient1 && elAmbient2) {
      const ot = now * 0.00028;
      const ax = (Math.sin(ot) * 11 + 11).toFixed(1);
      const ay = (Math.cos(ot * 0.8) * 7 + 7).toFixed(1);
      const as = (1 + audioSmooth.bass * 0.24).toFixed(3);
      elAmbient1.style.transform = `translate3d(${ax}px, ${ay}px, 0) scale(${as})`;
      const bx = (-Math.sin(ot * 0.78) * 12 - 12).toFixed(1);
      const by = (-Math.cos(ot * 0.65) * 5 - 5).toFixed(1);
      const bs = (1 + audioSmooth.energy * 0.2).toFixed(3);
      elAmbient2.style.transform = `translate3d(${bx}px, ${by}px, 0) scale(${bs})`;
    }

    // Pure GPU transform: scaleY() equalizers at ~20Hz (ZERO 60fps layout reflows!)
    if (now - lastMiniEqMs >= 48) {
      lastMiniEqMs = now;
      const t = now * 0.006;
      for (let i = 0; i < artEqBars.length; i++) {
        const bandVal = audioSmooth.bands[i * 3] || 0;
        const idleWave = state.isPlaying ? (0.22 + Math.abs(Math.sin(t + i * 0.9)) * 0.35) : 0.12;
        const v = state.isPlaying ? Math.max(idleWave * 0.65, bandVal) : 0.14;
        artEqBars[i].style.transform = `scaleY(${(0.22 + v * 0.78).toFixed(3)})`;
      }
      for (let i = 0; i < waveInlineBars.length; i++) {
        const bandVal = audioSmooth.bands[i * 2 + 1] || 0;
        const idleWave = state.isPlaying ? (0.18 + Math.abs(Math.sin(t * 0.85 + i * 0.7)) * 0.32) : 0.12;
        const v = state.isPlaying ? Math.max(idleWave * 0.6, bandVal) : 0.14;
        waveInlineBars[i].style.transform = `scaleY(${(0.25 + v * 0.75).toFixed(3)})`;
      }
    }

    // Temporary volume HUD or 1:1 synced lyric line matching Stage timing
    updateMiniLyric(pos, false);

    const nextMiniDelay = state.isPlaying ? 30 : 110;
    miniTimerId = setTimeout(() => {
      miniTimerId = 0;
      if (!document.hidden) miniRafId = requestAnimationFrame(tick);
    }, nextMiniDelay);
  }
  document.addEventListener('visibilitychange', () => { if (!document.hidden) ensureMiniRaf(); });
  ensureMiniRaf();

  function setDrawerOpen(open) {
    if (hoverOpenTimer) { clearTimeout(hoverOpenTimer); hoverOpenTimer = 0; }
    if (hoverCloseTimer) { clearTimeout(hoverCloseTimer); hoverCloseTimer = 0; }

    if (open) {
      if (closeHideTimer) { clearTimeout(closeHideTimer); closeHideTimer = 0; }
      const wasOpen = drawerOpen;
      drawerOpen = true;
      elDrawer.hidden = false;
      elCard.classList.add('has-drawer');
      elBtnDrawer.classList.toggle('is-active', drawerPinned);
      if (!wasOpen) {
        post({ type: 'setMiniHeight', height: EXPANDED_H });
        elDrawer.classList.remove('is-open');
        requestAnimationFrame(() => {
          if (drawerOpen) elDrawer.classList.add('is-open');
        });
      } else {
        elDrawer.classList.add('is-open');
      }
    } else {
      if (!drawerOpen) return;
      drawerOpen = false;
      elDrawer.classList.remove('is-open');
      elBtnDrawer.classList.remove('is-active');
      if (closeHideTimer) clearTimeout(closeHideTimer);
      closeHideTimer = setTimeout(() => {
        closeHideTimer = 0;
        if (drawerOpen) return;
        elDrawer.hidden = true;
        elCard.classList.remove('has-drawer');
        post({ type: 'setMiniHeight', height: COMPACT_H });
      }, 175);
    }
  }

  function scheduleHoverClose() {
    if (drawerPinned || isDraggingMiniVol || isSeeking || !drawerOpen) return;
    if (hoverCloseTimer) clearTimeout(hoverCloseTimer);
    hoverCloseTimer = setTimeout(() => {
      hoverCloseTimer = 0;
      if (!pointerInsideCard && !drawerPinned && !isDraggingMiniVol && !isSeeking) {
        setDrawerOpen(false);
      }
    }, 240);
  }

  const checkBottomRimHover = (e) => {
    const r = elCard.getBoundingClientRect();
    const localY = e.clientY - r.top;
    elCard.style.setProperty('--mx', (e.clientX - r.left).toFixed(1) + 'px');
    elCard.style.setProperty('--my', localY.toFixed(1) + 'px');

    if (drawerOpen) {
      if (hoverCloseTimer) { clearTimeout(hoverCloseTimer); hoverCloseTimer = 0; }
      return;
    }

    // Trigger bottom pop-out on the lower rim (<28px from bottom) AND never while interacting
    // with the seek bar or playback controls so the card NEVER jumps out from under your mouse mid-click!
    const onInteractive = !!(e.target && e.target.closest && e.target.closest('.mini-progress, .mini-controls, .mini-top-tools'));
    if (!isSeeking && !isDraggingMiniVol && !onInteractive && localY >= r.height - 28) {
      if (!hoverOpenTimer) {
        hoverOpenTimer = setTimeout(() => {
          hoverOpenTimer = 0;
          if (pointerInsideCard && !drawerOpen && !isSeeking && !isDraggingMiniVol) setDrawerOpen(true);
        }, 90);
      }
    } else if (hoverOpenTimer) {
      clearTimeout(hoverOpenTimer);
      hoverOpenTimer = 0;
    }
  };

  // Cursor spotlight tracking + smooth hover-bottom pop-out utility drawer!
  elCard.addEventListener('pointerenter', (e) => {
    pointerInsideCard = true;
    if (hoverCloseTimer) { clearTimeout(hoverCloseTimer); hoverCloseTimer = 0; }
    checkBottomRimHover(e);
  });

  elCard.addEventListener('pointermove', (e) => {
    pointerInsideCard = true;
    checkBottomRimHover(e);
  });

  const handlePointerExit = () => {
    pointerInsideCard = false;
    if (hoverOpenTimer) { clearTimeout(hoverOpenTimer); hoverOpenTimer = 0; }
    scheduleHoverClose();
  };
  elCard.addEventListener('pointerleave', handlePointerExit);
  document.addEventListener('mouseleave', handlePointerExit);
  window.addEventListener('blur', handlePointerExit);

  function stepMiniVolume(delta) {
    const cur = state.muted ? 0 : (state.volume ?? 100);
    let nextVol = Math.max(0, Math.min(200, cur + delta));
    if ((cur < 100 && nextVol > 100) || (cur > 100 && nextVol < 100)) nextVol = 100;
    state.volume = nextVol;
    state.muted = nextVol === 0;
    syncMiniVolUi(nextVol, state.muted);
    volToastText = nextVol > 100
      ? (isVi() ? `Khuếch đại: ${nextVol}%` : `Volume Boost: ${nextVol}%`)
      : (isVi() ? `Âm lượng Spotify: ${nextVol}%` : `Spotify Volume: ${nextVol}%`);
    volToastUntil = Date.now() + 1250;
    post({ type: 'setVolume', volume: nextVol });
  }

  // Mouse-wheel Spotify volume directly on Mini-Player card! (0..200% Boost)
  elCard.addEventListener('wheel', (e) => {
    e.preventDefault();
    stepMiniVolume(e.deltaY < 0 ? 5 : -5);
  }, { passive: false });

  function bindVolStepButton(btn, delta) {
    if (!btn) return;
    let holdTimer = 0;
    let repeatTimer = 0;
    let didHold = false;
    const stopHold = () => {
      if (holdTimer) { clearTimeout(holdTimer); holdTimer = 0; }
      if (repeatTimer) { clearInterval(repeatTimer); repeatTimer = 0; }
    };
    btn.addEventListener('pointerdown', (e) => {
      if (e.button !== 0) return;
      didHold = false;
      stopHold();
      holdTimer = setTimeout(() => {
        didHold = true;
        stepMiniVolume(delta);
        repeatTimer = setInterval(() => stepMiniVolume(delta), 110);
      }, 360);
    });
    btn.addEventListener('pointerup', stopHold);
    btn.addEventListener('pointerleave', stopHold);
    btn.addEventListener('pointercancel', stopHold);
    btn.addEventListener('click', () => {
      if (didHold) { didHold = false; return; }
      stepMiniVolume(delta);
    });
  }
  bindVolStepButton($('btnVolDown'), -5);
  bindVolStepButton($('btnVolUp'), 5);

  elCard.addEventListener('pointerdown', (e) => {
    if (e.button !== 0) return;
    if (e.target.closest('button, input, .mini-progress')) return;
    post({ type: 'dragStart', window: 'mini' });
  });

  $('miniArtWrap').addEventListener('dblclick', () => post({ type: 'switchToStage' }));
  $('btnPrev').addEventListener('click', () => {
    const now = performance.now();
    if (now - lastTrackSkipMs < 220) return;
    lastTrackSkipMs = now;
    seekSettleUntil = 0;
    post({ type: 'prev' });
  });
  $('btnPlayPause').addEventListener('click', () => post({ type: 'playPause' }));
  $('btnNext').addEventListener('click', () => {
    const now = performance.now();
    if (now - lastTrackSkipMs < 220) return;
    lastTrackSkipMs = now;
    seekSettleUntil = 0;
    post({ type: 'next' });
  });
  $('btnExpand').addEventListener('click', () => post({ type: 'switchToStage' }));

  elBtnPin.addEventListener('click', () => {
    post({ type: 'updateSettings', miniAlwaysOnTop: !settings.miniAlwaysOnTop });
  });

  elBtnDrawer.addEventListener('click', () => {
    drawerPinned = !drawerPinned;
    setDrawerOpen(drawerPinned);
  });

  elBtnWallpaper.addEventListener('click', () => {
    post({ type: 'toggleWallpaper', enabled: !settings.wallpaperEnabled });
  });

  $('btnSnapCorner').addEventListener('click', () => post({ type: 'snapMiniBottomRight' }));
  $('btnMute').addEventListener('click', () => {
    const nextMuted = !state.muted;
    state.muted = nextMuted;
    if (!nextMuted && state.volume === 0) state.volume = 40;
    syncMiniVolUi(state.volume, state.muted);
    post({ type: 'toggleMute' });
  });
  elVol.addEventListener('pointerdown', () => { isDraggingMiniVol = true; });
  const endVolDrag = () => {
    if (!isDraggingMiniVol) return;
    isDraggingMiniVol = false;
    if (!pointerInsideCard) scheduleHoverClose();
  };
  window.addEventListener('pointerup', endVolDrag, { passive: true });
  window.addEventListener('pointercancel', endVolDrag, { passive: true });
  elVol.addEventListener('input', (e) => {
    let v = Math.max(0, Math.min(200, Number(e.target.value)));
    if (v >= 98 && v <= 102) v = 100;
    state.volume = v;
    state.muted = v === 0;
    syncMiniVolUi(v, state.muted);
    post({ type: 'setVolume', volume: v });
  });

  const previewSeekAt = (e) => {
    if (!state.durationMs) return false;
    const rect = elProgress.getBoundingClientRect();
    if (!rect || rect.width <= 10) return false;
    const ratio = Math.max(0, Math.min(1, (e.clientX - rect.left) / rect.width));
    const maxSeek = Math.max(0, state.durationMs - 1000);
    seekPreviewMs = Math.min(maxSeek, Math.round(ratio * state.durationMs));
    applyMiniProgress(state.durationMs > 0 ? (seekPreviewMs / state.durationMs) : ratio);
    const eStr = formatTime(seekPreviewMs);
    if (eStr !== lastElapsedStr) { lastElapsedStr = eStr; elElapsed.textContent = eStr; }
    updateMiniLyric(seekPreviewMs, true);
    return true;
  };
  elProgress.addEventListener('pointerdown', (e) => {
    if (e.button !== 0 || !state.durationMs) return;
    e.preventDefault();
    e.stopPropagation();
    if (hoverOpenTimer) { clearTimeout(hoverOpenTimer); hoverOpenTimer = 0; }
    isSeeking = true;
    try { elProgress.setPointerCapture(e.pointerId); } catch {}
    if (!previewSeekAt(e)) { isSeeking = false; return; }
    const move = (ev) => previewSeekAt(ev);
    const commit = (ev) => {
      elProgress.removeEventListener('pointermove', move);
      elProgress.removeEventListener('pointerup', commit);
      elProgress.removeEventListener('pointercancel', commit);
      try { if (elProgress.hasPointerCapture(e.pointerId)) elProgress.releasePointerCapture(e.pointerId); } catch {}
      if (ev && ev.type === 'pointerup') previewSeekAt(ev);
      isSeeking = false;
      state.positionMs = seekPreviewMs;
      state.updatedAtMs = Date.now();
      clockAnchorPosMs = seekPreviewMs;
      clockAnchorPerfMs = performance.now();
      seekSettleUntil = performance.now() + 950;
      post({ type: 'seek', positionMs: seekPreviewMs });
      updateMiniLyric(seekPreviewMs, true);
      if (!pointerInsideCard) scheduleHoverClose();
    };
    elProgress.addEventListener('pointermove', move);
    elProgress.addEventListener('pointerup', commit);
    elProgress.addEventListener('pointercancel', commit);
  });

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
    syncMiniClock(state.positionMs, state.updatedAtMs, state.isPlaying, playChanged);
    if (playChanged) {
      document.body.classList.toggle('is-playing', !!state.isPlaying);
      elLiveBadge.classList.toggle('is-idle', !state.connected || !state.isPlaying);
    }
    if (!isDraggingMiniVol && state.volumeAvailable) {
      syncMiniVolUi(state.volume, state.muted);
    }
    if (!isSeeking) updateMiniLyric(getPosMs(), false);
  }

  function applyState(next) {
    if (!next) return;
    const trackChanged = !!(next.trackKey && next.trackKey !== state.trackKey);
    const lyricsJustArrived = state.lyricsStatus !== 'synced' && next.lyricsStatus === 'synced';
    state = { ...state, ...next };
    if (trackChanged) {
      seekSettleUntil = 0;
      isSeeking = false;
      lastLyricIdx = -2;
      lastSubText = '';
      liveOverridePalette = null;
    }
    syncMiniClock(state.positionMs, state.updatedAtMs, state.isPlaying, trackChanged || lyricsJustArrived);
    document.body.classList.toggle('is-playing', !!state.isPlaying);

    const artSrc = state.artworkUrl || FALLBACK_ART;
    if (artSrc !== lastArtSrc) {
      lastArtSrc = artSrc;
      elArt.src = artSrc;
      elArt.classList.remove('art-pop');
      void elArt.offsetWidth;
      elArt.classList.add('art-pop');
    }

    const newTitle = state.title || (isVi() ? 'Chưa phát nhạc' : 'No Track Playing');
    if (newTitle !== lastTitleText) {
      lastTitleText = newTitle;
      elTitle.textContent = newTitle;
      refreshMarquee(elTitleBox, elTitle);
    }

    elLiveBadge.classList.toggle('is-idle', !state.connected || !state.isPlaying);
    applyAdaptiveMiniPalette();

    if (!isDraggingMiniVol && state.volumeAvailable) {
      syncMiniVolUi(state.volume, state.muted);
    }
    updateMiniLyric(getPosMs(), trackChanged || lyricsJustArrived);
  }

  function applySettings(next) {
    if (!next) return;
    settings = { ...settings, ...next };
    document.documentElement.lang = isVi() ? 'vi' : 'en';
    elBtnPin.classList.toggle('is-active', !!settings.miniAlwaysOnTop);
    elBtnWallpaper.classList.toggle('is-on', !!settings.wallpaperEnabled);
    if (isVi()) {
      elBtnWallpaperText.textContent = settings.wallpaperEnabled ? 'Nền: BẬT' : 'Nền nhạc';
      if (elBtnSnapCornerText) elBtnSnapCornerText.textContent = 'Góc phải';
    } else {
      elBtnWallpaperText.textContent = settings.wallpaperEnabled ? 'Wall: ON' : 'Wallpaper';
      if (elBtnSnapCornerText) elBtnSnapCornerText.textContent = 'Dock';
    }
    if (!state.title) {
      const idleTitle = isVi() ? 'Chưa phát nhạc' : 'No Track Playing';
      lastTitleText = idleTitle;
      elTitle.textContent = idleTitle;
    }
    applyAdaptiveMiniPalette();
  }

  if (host) {
    host.addEventListener('message', (ev) => {
      const msg = ev.data;
      if (!msg || typeof msg !== 'object') return;
      if (msg.type === 'tick') { applyTick(msg.data); ensureMiniRaf(); }
      else if (msg.type === 'state') { applyState(msg.data); ensureMiniRaf(); }
      else if (msg.type === 'settings') applySettings(msg.data);
      else if (msg.type === 'livePalette') {
        liveOverridePalette = { primary: msg.primary, secondary: msg.secondary, accent: msg.accent };
        applyAdaptiveMiniPalette();
      } else if (msg.type === 'audio') {
        audioTarget.bass = msg.bass || 0;
        audioTarget.energy = msg.energy || 0;
        audioTarget.flux = msg.flux || 0;
        miniFluxHist.push(Math.min(1, (msg.flux || 0) * 1.4 + (msg.bass || 0) * 0.5));
        if (miniFluxHist.length > 60) miniFluxHist.shift();
        if (settings.colorTheme === 'vibe') applyAdaptiveMiniPalette();
        if (Array.isArray(msg.bands)) audioTarget.bands = msg.bands;
      }
    });
    post({ type: 'ready' });
  } else {
    const hash = location.hash;
    const isMono = hash.includes('mono');
    applySettings({ ...settings, colorTheme: 'theme', language: 'en' });
    applyState({
      connected: true,
      isPlaying: true,
      trackKey: isMono ? 'mini_mono' : 'mini_demo',
      title: isMono ? 'Autobahn Nights - Slowed' : 'still love you - Slowed',
      artist: isMono ? 'akiaura' : 'GLM-RST',
      artworkUrl: FALLBACK_ART,
      positionMs: 144000,
      durationMs: 256000,
      updatedAtMs: Date.now(),
      volume: 82,
      volumeAvailable: true,
      palette: isMono
        ? { primary: '#b4b6bc', secondary: '#18181b', accent: '#e4e6ec' }
        : { primary: '#9d74f4', secondary: '#251747', accent: '#dbb8ff' },
      lyricsStatus: 'synced',
      lyrics: [{ timeMs: 135000, text: isMono ? 'Drop a gear and disappear into the charcoal night' : 'And we were running out, through the violet midnight glow' }]
    });
    if (hash.includes('drawer')) elBtnDrawer.click();
    setInterval(() => {
      audioTarget.bass = 0.35 + Math.abs(Math.sin(Date.now() * 0.006)) * 0.5;
      audioTarget.energy = 0.45;
      audioTarget.bands = audioTarget.bands.map((_, i) => 0.25 + Math.abs(Math.sin(Date.now() * 0.008 + i * 0.6)) * 0.7);
    }, 60);
  }
})();
