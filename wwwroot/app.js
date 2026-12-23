// SpotGet Frontend

function downloadBlob(blob, filename) {
    const objectUrl = URL.createObjectURL(blob);
    const anchor = document.createElement('a');
    anchor.href = objectUrl;
    anchor.download = filename;
    anchor.style.display = 'none';
    document.body.appendChild(anchor);
    anchor.click();
    anchor.remove();
    window.setTimeout(() => URL.revokeObjectURL(objectUrl), 60_000);
}

const form = document.getElementById('trackForm');
const urlInput = document.getElementById('spotifyUrl');
const pasteBtn = document.getElementById('pasteBtn');
const submitBtn = document.getElementById('submitBtn');
const btnText = submitBtn.querySelector('.btn-text');
const btnLoader = submitBtn.querySelector('.btn-loader');

const errorSection = document.getElementById('errorSection');
const downloadNotification = document.getElementById('downloadNotification');
const downloadNotificationMessage = document.getElementById('downloadNotificationMessage');
let downloadNotificationTimeout;
let downloadNotificationHideTimeout;
let downloadNotificationFrame;
const errorMessage = document.getElementById('errorMessage');

const resultSection = document.getElementById('resultSection');
const collectionSection = document.getElementById('collectionSection');
const collectionTitle = document.getElementById('collectionTitle');
const collectionType = document.getElementById('collectionType');
const collectionCoverWrap = document.getElementById('collectionCoverWrap');
const collectionCover = document.getElementById('collectionCover');
const downloadCollectionCoverBtn = document.getElementById('downloadCollectionCoverBtn');
const collectionTrackCount = document.getElementById('collectionTrackCount');
const collectionTrackList = document.getElementById('collectionTrackList');
const collectionSpotifyLink = document.getElementById('collectionSpotifyLink');
const downloadCollectionBtn = document.getElementById('downloadCollectionBtn');
const collectionDlText = downloadCollectionBtn.querySelector('.collection-dl-text');
const collectionDlLoader = downloadCollectionBtn.querySelector('.collection-dl-loader');
const collectionDlProgress = downloadCollectionBtn.querySelector('.collection-dl-progress');
const collectionProgressTrack = downloadCollectionBtn.querySelector('.download-progress-track');
const collectionProgressFill = collectionProgressTrack.querySelector('.download-progress-fill');
const coverImg = document.getElementById('coverImg');
const trackTitle = document.getElementById('trackTitle');
const trackArtist = document.getElementById('trackArtist');
const trackAlbum = document.getElementById('trackAlbum');
const trackDuration = document.getElementById('trackDuration');
const trackLink = document.getElementById('trackLink');

const downloadBtn = document.getElementById('downloadBtn');
const dlText = downloadBtn.querySelector('.dl-text');
const dlLoader = downloadBtn.querySelector('.dl-loader');
const downloadProgressTrack = downloadBtn.querySelector('.download-progress-track');
const downloadProgressFill = downloadProgressTrack.querySelector('.download-progress-fill');
const downloadProgressLabel = downloadBtn.querySelector('.download-progress-label');

const downloadFormatBtn = document.getElementById('downloadFormatBtn');
const collectionFormatBtn = document.getElementById('collectionFormatBtn');
const formatDropdowns = Array.from(document.querySelectorAll('[data-format-dropdown]'));
const supportedFormats = ['mp3', 'flac', 'wav'];
const supportedQualities = ['128', '192', '320'];
let selectedFormat = supportedFormats.includes(localStorage.getItem('spotget_format'))
    ? localStorage.getItem('spotget_format')
    : 'mp3';
let selectedQuality = supportedQualities.includes(localStorage.getItem('spotget_quality'))
    ? localStorage.getItem('spotget_quality')
    : '320';
const formatMenuCloseTimers = new WeakMap();
const formatMenuOpenFrames = new WeakMap();

function getFormatLabel(format = selectedFormat) {
    return format.toUpperCase();
}

function updateFormatUI() {
    const label = getFormatLabel();
    const t = translations[currentLang];
    if (dlText && t.downloadFormatLabel) {
        dlText.textContent = t.downloadFormatLabel.replace('{format}', label);
    }
    if (collectionDlText && t.downloadCollectionFormat) {
        collectionDlText.textContent = t.downloadCollectionFormat.replace('{format}', label);
    }
    document.querySelectorAll('.format-option').forEach(option => {
        option.setAttribute('aria-checked', String(option.dataset.format === selectedFormat));
    });
    document.querySelectorAll('.quality-picker').forEach(picker => {
        picker.hidden = selectedFormat !== 'mp3';
    });
    document.querySelectorAll('.quality-option').forEach(option => {
        option.setAttribute('aria-checked', String(option.dataset.quality === selectedQuality));
    });
}

function setSelectedFormat(format) {
    if (!supportedFormats.includes(format)) return;
    selectedFormat = format;
    localStorage.setItem('spotget_format', format);
    updateFormatUI();
}

function setSelectedQuality(quality) {
    if (!supportedQualities.includes(quality)) return;
    selectedQuality = quality;
    localStorage.setItem('spotget_quality', quality);
    updateFormatUI();
}

function closeFormatMenu(container, restoreFocus = false) {
    if (!container) return;
    const toggle = container.querySelector('.download-split-toggle');
    const menu = container.querySelector('.format-menu');
    const card = container.closest('.result-card, .collection-card');
    if (!toggle || !menu) return;

    const pendingOpenFrame = formatMenuOpenFrames.get(menu);
    if (pendingOpenFrame) {
        cancelAnimationFrame(pendingOpenFrame);
        formatMenuOpenFrames.delete(menu);
    }

    if (toggle.getAttribute('aria-expanded') !== 'true') return;

    toggle.setAttribute('aria-expanded', 'false');
    menu.classList.remove('is-open');
    const previousTimer = formatMenuCloseTimers.get(menu);
    if (previousTimer) window.clearTimeout(previousTimer);

    const finishClose = () => {
        if (menu.classList.contains('is-open')) return;
        menu.hidden = true;
        if (card) card.classList.remove('is-format-menu-open');
    };

    if (prefersReducedMotion) {
        finishClose();
    } else {
        formatMenuCloseTimers.set(menu, window.setTimeout(finishClose, 160));
    }

    if (restoreFocus) toggle.focus();
}

function closeAllFormatMenus(exceptContainer = null, restoreFocus = false) {
    formatDropdowns.forEach(container => {
        if (container !== exceptContainer) closeFormatMenu(container, restoreFocus);
    });
}

function openFormatMenu(container, focusSelected = false) {
    const toggle = container.querySelector('.download-split-toggle');
    const menu = container.querySelector('.format-menu');
    const card = container.closest('.result-card, .collection-card');
    if (!toggle || !menu || toggle.disabled) return;

    closeAllFormatMenus(container);
    const previousTimer = formatMenuCloseTimers.get(menu);
    if (previousTimer) {
        window.clearTimeout(previousTimer);
        formatMenuCloseTimers.delete(menu);
    }
    const previousFrame = formatMenuOpenFrames.get(menu);
    if (previousFrame) {
        cancelAnimationFrame(previousFrame);
        formatMenuOpenFrames.delete(menu);
    }

    if (card) card.classList.add('is-format-menu-open');
    const wasHidden = menu.hidden;
    menu.hidden = false;
    toggle.setAttribute('aria-expanded', 'true');

    if (wasHidden && !prefersReducedMotion) {
        void menu.offsetWidth;
    }

    const activateMenu = () => {
        formatMenuOpenFrames.delete(menu);
        if (toggle.getAttribute('aria-expanded') !== 'true') return;
        menu.classList.add('is-open');
        if (focusSelected) {
            const active = menu.querySelector('.format-option[aria-checked="true"], .quality-option[aria-checked="true"]') || menu.querySelector('.format-option');
            if (active) active.focus();
        }
    };

    if (!wasHidden || prefersReducedMotion) {
        activateMenu();
    } else {
        formatMenuOpenFrames.set(menu, requestAnimationFrame(activateMenu));
    }
}

formatDropdowns.forEach(container => {
    const toggle = container.querySelector('.download-split-toggle');
    const menu = container.querySelector('.format-menu');
    if (!toggle || !menu) return;

    toggle.addEventListener('click', (e) => {
        e.stopPropagation();
        if (toggle.getAttribute('aria-expanded') === 'true') closeFormatMenu(container);
        else openFormatMenu(container, false);
    });

    toggle.addEventListener('keydown', (e) => {
        if (e.key === 'ArrowDown' || e.key === 'Enter' || e.key === ' ') {
            e.preventDefault();
            openFormatMenu(container, true);
        }
    });

    menu.addEventListener('keydown', (e) => {
        const options = Array.from(menu.querySelectorAll('.format-option, .quality-option')).filter(option => !option.closest('[hidden]'));
        const currentIndex = options.indexOf(document.activeElement);
        if (e.key === 'Escape') {
            e.preventDefault();
            closeFormatMenu(container, true);
        } else if (e.key === 'ArrowDown') {
            e.preventDefault();
            options[(currentIndex + 1 + options.length) % options.length]?.focus();
        } else if (e.key === 'ArrowUp') {
            e.preventDefault();
            options[(currentIndex - 1 + options.length) % options.length]?.focus();
        } else if (e.key === 'Home') {
            e.preventDefault();
            options[0]?.focus();
        } else if (e.key === 'End') {
            e.preventDefault();
            options[options.length - 1]?.focus();
        } else if (e.key === 'Tab') {
            closeFormatMenu(container);
        }
    });

    menu.querySelectorAll('.format-option').forEach(option => {
        option.addEventListener('click', () => {
            setSelectedFormat(option.dataset.format);
            if (option.dataset.format === 'mp3') {
                menu.querySelector('.quality-option[aria-checked="true"]')?.focus();
            } else {
                closeFormatMenu(container, true);
            }
        });
    });
    menu.querySelectorAll('.quality-option').forEach(option => {
        option.addEventListener('click', () => {
            setSelectedQuality(option.dataset.quality);
            closeFormatMenu(container, true);
        });
    });
});

document.addEventListener('click', (e) => {
    if (!e.target.closest('[data-format-dropdown]')) closeAllFormatMenus();
});

document.addEventListener('keydown', (e) => {
    if (e.key === 'Escape') closeAllFormatMenus(null, false);
});

const resultCover = document.querySelector('.result-cover');
const downloadCoverBtn = document.getElementById('downloadCoverBtn');
const coverOverlay = document.querySelector('.cover-overlay');
const previewProgress = document.getElementById('previewProgress');

const artistSection     = document.getElementById('artistSection');
const artistAvatarWrap  = document.querySelector('.artist-avatar-wrap');
const artistAvatar      = document.getElementById('artistAvatar');
const artistName        = document.getElementById('artistName');
const artistDescription = document.getElementById('artistDescription');
const artistLink        = document.getElementById('artistLink');
const artistLinkLabel   = document.getElementById('artistLinkLabel');

const topBar = document.querySelector('.top-right-actions');
const heroTitle = document.querySelector('.hero .logo h1');
if (topBar && heroTitle && 'IntersectionObserver' in window) {
    const titleObserver = new IntersectionObserver(([entry]) => {
        topBar.classList.toggle('is-scrolled', !entry.isIntersecting);
    }, { rootMargin: '-56px 0px 0px 0px', threshold: 0 });
    titleObserver.observe(heroTitle);
}

const audioVisualizer = document.getElementById('audioVisualizer');
const visualizerBars = [];
const visualizerBarCount = 96;
if (audioVisualizer) {
    for (let index = 0; index < visualizerBarCount; index++) {
        const bar = document.createElement('span');
        bar.className = 'audio-visualizer__bar';
        audioVisualizer.appendChild(bar);
        visualizerBars.push(bar);
    }
}

const prefersReducedMotion = window.matchMedia('(prefers-reduced-motion: reduce)').matches;
if (!prefersReducedMotion && 'IntersectionObserver' in window) {
    // One entrance per container: animate info cards themselves, not their child list items.
    const revealTargets = Array.from(document.querySelectorAll('.info-card'));
    let isInitialBatch = true;
    const revealObserver = new IntersectionObserver(entries => {
        const visibleEntries = entries.filter(entry => entry.isIntersecting);
        visibleEntries.forEach((entry, order) => {
            const delay = isInitialBatch
                ? 240 + (order === 0 ? 0 : 90)
                : (order === 0 ? 0 : 75);
            entry.target.style.setProperty('--reveal-delay', `${delay}ms`);
            entry.target.classList.add('is-visible');
            revealObserver.unobserve(entry.target);
        });
        isInitialBatch = false;
    }, { threshold: 0.1, rootMargin: '0px 0px -16px 0px' });

    revealTargets.forEach(element => {
        element.classList.add('scroll-reveal');
        revealObserver.observe(element);
    });
}

let currentAudio = null;
let isPlaying = false;
let currentCollection = null;
let audioContext = null;
let audioAnalyser = null;
let audioSourceNode = null;
let audioSourceElement = null;
let visualizerAnimationFrame = null;
let frequencyData = null;
let frequencyBands = [];
const VISUALIZER_MIN_LEVEL = 0.025;
let visualizerLevels = Array(visualizerBarCount).fill(VISUALIZER_MIN_LEVEL);
let lastVisualizerFrameTime = 0;
let isVisualizerFadingOut = false;
let visualizerFadeOutElapsed = 0;

function connectPreviewVisualizer(audio) {
    const AudioContextClass = window.AudioContext || window.webkitAudioContext;
    if (prefersReducedMotion || !visualizerBars.length || !AudioContextClass) return false;

    try {
        if (!audioContext) {
            audioContext = new AudioContextClass();
            audioAnalyser = audioContext.createAnalyser();
            audioAnalyser.fftSize = 1024;
            audioAnalyser.smoothingTimeConstant = 0.86;
            audioAnalyser.connect(audioContext.destination);
            frequencyData = new Uint8Array(audioAnalyser.frequencyBinCount);
            const minBin = 1;
            const maxBin = Math.max(minBin + 1, Math.floor(frequencyData.length * 0.72));
            frequencyBands = visualizerBars.map((_, index) => ({
                start: Math.floor(minBin * (maxBin / minBin) ** (index / visualizerBarCount)),
                end: Math.max(
                    Math.floor(minBin * (maxBin / minBin) ** (index / visualizerBarCount)) + 1,
                    Math.floor(minBin * (maxBin / minBin) ** ((index + 1) / visualizerBarCount))
                )
            }));
        }

        if (audioSourceNode && audioSourceElement === audio) return true;
        if (audioSourceNode) audioSourceNode.disconnect();
        audioSourceNode = audioContext.createMediaElementSource(audio);
        audioSourceElement = audio;
        audioSourceNode.connect(audioAnalyser);
        return true;
    } catch {
        audioSourceNode = null;
        audioSourceElement = null;
        return false;
    }
}

function renderVisualizerFrame(timestamp) {
    const deltaTime = lastVisualizerFrameTime
        ? Math.min(timestamp - lastVisualizerFrameTime, 50)
        : 16.67;
    lastVisualizerFrameTime = timestamp;

    if (!isVisualizerFadingOut && (!audioAnalyser || !currentAudio || currentAudio.paused)) {
        stopPreviewVisualizer();
        if (!isVisualizerFadingOut) return;
    }

    if (isVisualizerFadingOut) {
        visualizerFadeOutElapsed += deltaTime;
        const decayBlend = 1 - Math.exp(-deltaTime / 240);
        let maxRemaining = 0;

        visualizerBars.forEach((bar, index) => {
            const nextLevel = visualizerLevels[index] + (VISUALIZER_MIN_LEVEL - visualizerLevels[index]) * decayBlend;
            visualizerLevels[index] = nextLevel;
            bar.style.transform = `scaleY(${nextLevel.toFixed(3)})`;
            const remaining = Math.abs(nextLevel - VISUALIZER_MIN_LEVEL);
            if (remaining > maxRemaining) maxRemaining = remaining;
        });

        if ((maxRemaining < 0.002 && visualizerFadeOutElapsed >= 650) || visualizerFadeOutElapsed >= 1200) {
            visualizerLevels.fill(VISUALIZER_MIN_LEVEL);
            visualizerBars.forEach(bar => { bar.style.transform = `scaleY(${VISUALIZER_MIN_LEVEL})`; });
            visualizerAnimationFrame = null;
            lastVisualizerFrameTime = 0;
            isVisualizerFadingOut = false;
            visualizerFadeOutElapsed = 0;
            return;
        }

        visualizerAnimationFrame = requestAnimationFrame(renderVisualizerFrame);
        return;
    }

    audioAnalyser.getByteFrequencyData(frequencyData);
    const binCount = frequencyData.length;

    visualizerBars.forEach((bar, index) => {
        const { start, end } = frequencyBands[index];
        let sum = 0;
        for (let bin = start; bin < Math.min(end, binCount); bin++) sum += frequencyData[bin];
        const average = sum / Math.max(1, Math.min(end, binCount) - start);
        const targetLevel = VISUALIZER_MIN_LEVEL + (average / 255) * 0.78;
        const responseTime = targetLevel > visualizerLevels[index] ? 95 : 230;
        const blend = 1 - Math.exp(-deltaTime / responseTime);
        visualizerLevels[index] += (targetLevel - visualizerLevels[index]) * blend;
        bar.style.transform = `scaleY(${visualizerLevels[index].toFixed(3)})`;
    });

    visualizerAnimationFrame = requestAnimationFrame(renderVisualizerFrame);
}

function startPreviewVisualizer() {
    if (!audioAnalyser) return;
    isVisualizerFadingOut = false;
    visualizerFadeOutElapsed = 0;
    document.body.classList.add('audio-preview-playing');

    if (visualizerAnimationFrame !== null) return;
    lastVisualizerFrameTime = 0;
    visualizerAnimationFrame = requestAnimationFrame(renderVisualizerFrame);
}

function stopPreviewVisualizer() {
    document.body.classList.remove('audio-preview-playing');

    if (prefersReducedMotion || visualizerAnimationFrame === null) {
        if (visualizerAnimationFrame !== null) {
            cancelAnimationFrame(visualizerAnimationFrame);
            visualizerAnimationFrame = null;
        }
        isVisualizerFadingOut = false;
        visualizerFadeOutElapsed = 0;
        lastVisualizerFrameTime = 0;
        visualizerLevels.fill(VISUALIZER_MIN_LEVEL);
        visualizerBars.forEach(bar => { bar.style.transform = `scaleY(${VISUALIZER_MIN_LEVEL})`; });
        return;
    }

    if (!isVisualizerFadingOut) {
        isVisualizerFadingOut = true;
        visualizerFadeOutElapsed = 0;
    }
}

// Paste button
pasteBtn.addEventListener('click', async () => {
    try {
        const text = await navigator.clipboard.readText();
        urlInput.value = text;
        urlInput.focus();
    } catch {
        // Clipboard API may be blocked — ignore silently
    }
});

// Form submit
form.addEventListener('submit', async (e) => {
    e.preventDefault();

    const url = urlInput.value.trim();
    if (!url) return;

    setLoading(true);
    closeAllFormatMenus();
    hideError();
    hideResult();
    stopAudio();

    try {
        const collectionMatch = url.match(/spotify\.com\/(?:embed\/)?(album|playlist)\/[a-zA-Z0-9]{22}/i);
        const endpoint = collectionMatch ? '/api/collection-info' : '/api/track-info';
        const response = await fetch(endpoint, {
            method: 'POST',
            headers: { 'Content-Type': 'application/json' },
            body: JSON.stringify({ url }),
        });

        const data = await response.json();

        if (!response.ok) {
            showError(translateError(data.error || data.detail,
                translations[currentLang][collectionMatch ? 'errCollection' : 'errSpotify']));
            return;
        }

        if (collectionMatch) showCollection(data);
        else showResult(data);
    } catch (err) {
        showError(translations[currentLang].errConn);
    } finally {
        setLoading(false);
    }
});

downloadCollectionBtn.addEventListener('click', async () => {
    const url = currentCollection?.spotifyUrl || urlInput.value.trim();
    if (!url) return;

    const format = selectedFormat;
    closeAllFormatMenus();
    setCollectionDownloadLoading(true);
    hideError();
    try {
        const startResponse = await fetch('/api/download-collection', {
            method: 'POST',
            headers: { 'Content-Type': 'application/json', 'Accept': 'application/json' },
            body: JSON.stringify({ url, format, quality: selectedQuality }),
        });
        if (!startResponse.ok) {
            const data = await startResponse.json().catch(() => ({}));
            showError(translateError(data.error || data.detail, translations[currentLang].errCollection));
            return;
        }

        const { jobId } = await startResponse.json();
        if (!jobId) throw new Error('Missing collection download job id.');

        let jobStatus;
        while (true) {
            await new Promise(resolve => window.setTimeout(resolve, 4000));
            const statusResponse = await fetch(`/api/download-collection/${encodeURIComponent(jobId)}`, {
                cache: 'no-store',
            });
            if (statusResponse.status === 429) continue;
            if (!statusResponse.ok) {
                const data = await statusResponse.json().catch(() => ({}));
                showError(translateError(data.error || data.detail, translations[currentLang].errCollection));
                return;
            }

            jobStatus = await statusResponse.json();
            if (jobStatus.status === 'preparing') {
                collectionDlProgress.textContent = translations[currentLang].collectionPreparing;
                setProgress(collectionProgressTrack, collectionProgressFill, null, collectionDlProgress.textContent);
            } else if (jobStatus.status === 'downloading') {
                collectionDlProgress.textContent = translations[currentLang].collectionProgress
                    .replace('{progress}', jobStatus.progress)
                    .replace('{total}', jobStatus.total);
                setProgress(collectionProgressTrack, collectionProgressFill,
                    jobStatus.total > 0 ? jobStatus.progress / jobStatus.total * 100 : null,
                    collectionDlProgress.textContent);
            } else if (jobStatus.status === 'packing') {
                collectionDlProgress.textContent = translations[currentLang].collectionPacking;
                setProgress(collectionProgressTrack, collectionProgressFill, null, collectionDlProgress.textContent);
            } else if (jobStatus.status === 'sending') {
                collectionDlProgress.textContent = translations[currentLang].collectionSending;
                setProgress(collectionProgressTrack, collectionProgressFill, null, collectionDlProgress.textContent);
            }

            if (jobStatus.status === 'failed') {
                showError(translateError(jobStatus.error, translations[currentLang].errCollection));
                return;
            }
            if (jobStatus.status === 'completed') break;
        }

        const filename = jobStatus.fileName || `${collectionTitle.textContent || 'Spotify collection'}.zip`;
        collectionDlProgress.textContent = translations[currentLang].collectionSending;
        setProgress(collectionProgressTrack, collectionProgressFill, null, collectionDlProgress.textContent);
        const anchor = document.createElement('a');
        anchor.href = `/api/download-collection/${encodeURIComponent(jobId)}/file`;
        anchor.download = filename;
        document.body.appendChild(anchor);
        anchor.click();
        anchor.remove();

        while (true) {
            await new Promise(resolve => window.setTimeout(resolve, 5000));
            const statusResponse = await fetch(`/api/download-collection/${encodeURIComponent(jobId)}`, {
                cache: 'no-store',
            });
            if (statusResponse.status === 429) continue;
            if (!statusResponse.ok) break;
            jobStatus = await statusResponse.json();
            if (jobStatus.status === 'sending' || jobStatus.status === 'completed') {
                collectionDlProgress.textContent = translations[currentLang].collectionSending;
                continue;
            }
            if (jobStatus.status === 'failed') {
                showError(translateError(jobStatus.error, translations[currentLang].errCollection));
                return;
            }
            break;
        }

        showDownloadNotification(filename);

        const skippedTracks = Number(jobStatus.skipped || 0);
        if (skippedTracks > 0) {
            showWarning(translations[currentLang].partialDownload.replace('{count}', skippedTracks));
        }
    } catch {
        showError(translations[currentLang].errDlGeneric);
    } finally {
        setCollectionDownloadLoading(false);
    }
});

// Download button
downloadBtn.addEventListener('click', async () => {
    const url = urlInput.value.trim();
    if (!url) return;

    const format = selectedFormat;
    closeAllFormatMenus();
    setDownloadLoading(true);
    hideError();

    try {
        const response = await fetch('/api/download', {
            method: 'POST',
            headers: { 'Content-Type': 'application/json' },
            body: JSON.stringify({ url, format, quality: selectedQuality }),
        });

        if (!response.ok) {
            const data = await response.json().catch(() => ({}));
            showError(translateError(data.error || data.detail, translations[currentLang].errDl));
            return;
        }

        const blob = await readResponseBlob(response, percent => {
            const label = percent === null ? translations[currentLang].downloadPreparing : `${Math.round(percent)}%`;
            downloadProgressLabel.textContent = label;
            setProgress(downloadProgressTrack, downloadProgressFill, percent, label);
        });

        let filename = `${trackArtist.textContent} - ${trackTitle.textContent}.${format}`;
        const disposition = response.headers.get('Content-Disposition');
        if (disposition) {
            const utf8Match = disposition.match(/filename\*=UTF-8''([^;\n]*)/i);
            if (utf8Match && utf8Match[1]) {
                filename = decodeURIComponent(utf8Match[1]);
            } else {
                const match = disposition.match(/filename[^;=\n]*=((['"]).*?\2|[^;\n]*)/);
                if (match && match[1]) {
                    filename = decodeURIComponent(match[1].replace(/['"]/g, ''));
                }
            }
        }

        downloadBlob(blob, filename);
        showDownloadNotification(filename);

    } catch (err) {
        showError(translations[currentLang].errDlGeneric);
    } finally {
        setDownloadLoading(false);
    }
});

// Download Cover Image button
downloadCoverBtn.addEventListener('click', async (e) => {
    e.stopPropagation(); // Зупиняємо розповсюдження події, щоб не вмикати аудіопрев'ю

    const src = coverImg.src;
    if (!src) return;

    const filename = `${safeFilenamePart(trackArtist.textContent || 'Artist')} - ${safeFilenamePart(trackTitle.textContent || 'Track')} (Cover)`;
    await downloadCoverImage(src, filename, downloadCoverBtn);
});

downloadCollectionCoverBtn.addEventListener('click', async () => {
    const src = currentCollection?.coverUrl;
    if (!src) return;

    const filename = `${safeFilenamePart(currentCollection.title)} (Cover)`;
    await downloadCoverImage(src, filename, downloadCollectionCoverBtn);
});

async function downloadCoverImage(src, filename, button) {
    button.disabled = true;
    try {
        const response = await fetch('/api/download-cover', {
            method: 'POST',
            headers: { 'Content-Type': 'application/json' },
            body: JSON.stringify({ url: src, fileName: filename }),
        });
        if (!response.ok) {
            const data = await response.json().catch(() => ({}));
            showError(translateError(data.error || data.detail, translations[currentLang].errCover));
            return;
        }

        const blob = await response.blob();
        const disposition = response.headers.get('Content-Disposition') || '';
        const encodedName = disposition.match(/filename\*=UTF-8''([^;\n]*)/i);
        const downloadName = encodedName ? decodeURIComponent(encodedName[1]) : `${filename}.jpg`;
        downloadBlob(blob, downloadName);
        showDownloadNotification(downloadName);
    } catch {
        showError(translations[currentLang].errCover);
    } finally {
        button.disabled = false;
    }
}

// Preview Player

coverOverlay.addEventListener('click', () => {
    if (!currentAudio) return;

    if (isPlaying) {
        currentAudio.pause();
        isPlaying = false;
        stopPreviewVisualizer();
        updatePlayIcon(false);
    } else {
        const audio = currentAudio;
        const canVisualize = connectPreviewVisualizer(audio);
        if (canVisualize && audioContext.state === 'suspended') audioContext.resume().catch(() => {});

        audio.play().then(() => {
            if (currentAudio !== audio) return;
            isPlaying = true;
            updatePlayIcon(true);
            if (canVisualize) startPreviewVisualizer();
        }).catch(() => {
            if (currentAudio !== audio) return;
            isPlaying = false;
            stopPreviewVisualizer();
            updatePlayIcon(false);
        });
    }
});

function updatePlayIcon(playing) {
    if (playing) {
        resultCover.classList.add('playing');
        coverOverlay.innerHTML = `<svg width="48" height="48" viewBox="0 0 24 24" fill="white">
            <rect x="6" y="4" width="4" height="16"/>
            <rect x="14" y="4" width="4" height="16"/>
        </svg>`;
    } else {
        resultCover.classList.remove('playing');
        coverOverlay.innerHTML = `<svg width="48" height="48" viewBox="0 0 24 24" fill="white">
            <polygon points="5,3 19,12 5,21"/>
        </svg>`;
    }
}

function stopAudio() {
    if (currentAudio) {
        currentAudio.pause();
        currentAudio.currentTime = 0;
        currentAudio = null;
    }
    if (audioSourceNode) {
        audioSourceNode.disconnect();
        audioSourceNode = null;
        audioSourceElement = null;
    }
    stopPreviewVisualizer();
    isPlaying = false;
    previewProgress.style.transform = 'scaleX(0)';
    updatePlayIcon(false);
}

// Helpers

function setDownloadLoading(on) {
    downloadBtn.disabled = on;
    if (downloadFormatBtn) downloadFormatBtn.disabled = on;
    dlText.hidden = on;
    dlLoader.hidden = !on;
    if (on) {
        downloadProgressLabel.textContent = translations[currentLang].downloadPreparing;
        setProgress(downloadProgressTrack, downloadProgressFill, null, downloadProgressLabel.textContent);
    }
}

function setCollectionDownloadLoading(on) {
    downloadCollectionBtn.disabled = on;
    if (collectionFormatBtn) collectionFormatBtn.disabled = on;
    collectionDlText.hidden = on;
    collectionDlLoader.hidden = !on;
    collectionDlProgress.textContent = on ? translations[currentLang].collectionPreparing : '';
    if (on) setProgress(collectionProgressTrack, collectionProgressFill, null, collectionDlProgress.textContent);
}

function setProgress(track, fill, percent, label) {
    track.classList.toggle('is-indeterminate', percent === null);
    if (percent === null) {
        fill.style.transform = '';
        track.removeAttribute('aria-valuenow');
    } else {
        const bounded = Math.max(0, Math.min(100, percent));
        fill.style.transform = `scaleX(${(bounded / 100).toFixed(4)})`;
        track.setAttribute('aria-valuenow', String(Math.round(bounded)));
    }
    track.setAttribute('aria-valuetext', label);
}

async function readResponseBlob(response, onProgress) {
    const total = Number(response.headers.get('Content-Length'));
    if (!response.body) {
        const blob = await response.blob();
        onProgress(Number.isFinite(total) && total > 0 ? 100 : null);
        return blob;
    }

    const reader = response.body.getReader();
    const chunks = [];
    let received = 0;
    while (true) {
        const { done, value } = await reader.read();
        if (done) break;
        chunks.push(value);
        received += value.length;
        onProgress(Number.isFinite(total) && total > 0 ? received / total * 100 : null);
    }
    if (Number.isFinite(total) && total > 0) onProgress(100);
    return new Blob(chunks, { type: response.headers.get('Content-Type') || 'application/octet-stream' });
}

function setLoading(on) {
    submitBtn.disabled = on;
    btnText.hidden = on;
    btnLoader.hidden = !on;
}

function showError(message) {
    errorSection.classList.remove('warning');
    errorMessage.textContent = message;
    errorSection.hidden = false;
}

function showWarning(message) {
    errorSection.classList.add('warning');
    errorMessage.textContent = message;
    errorSection.hidden = false;
}

function showDownloadNotification(filename) {
    window.clearTimeout(downloadNotificationTimeout);
    window.clearTimeout(downloadNotificationHideTimeout);
    if (downloadNotificationFrame) {
        cancelAnimationFrame(downloadNotificationFrame);
        downloadNotificationFrame = null;
    }

    downloadNotificationMessage.textContent = translations[currentLang].downloadStarted.replace('{filename}', filename);
    const wasHidden = downloadNotification.hidden;
    downloadNotification.hidden = false;
    if (wasHidden && !prefersReducedMotion) {
        void downloadNotification.offsetWidth;
    }

    const showToast = () => {
        downloadNotificationFrame = null;
        downloadNotification.classList.add('is-visible');
    };

    if (wasHidden && !prefersReducedMotion) {
        downloadNotificationFrame = requestAnimationFrame(showToast);
    } else {
        showToast();
    }

    downloadNotificationTimeout = window.setTimeout(() => {
        downloadNotification.classList.remove('is-visible');
        downloadNotificationHideTimeout = window.setTimeout(() => {
            if (!downloadNotification.classList.contains('is-visible')) {
                downloadNotification.hidden = true;
            }
        }, prefersReducedMotion ? 0 : 180);
    }, 4500);
}

function hideError() {
    errorSection.classList.remove('warning');
    errorSection.hidden = true;
}

function showResult(track) {
    collectionSection.hidden = true;
    currentCollection = null;
    coverImg.src = track.coverUrl || '';
    coverImg.alt = `${track.album} — cover`;
    trackTitle.textContent = track.title;
    trackArtist.textContent = track.artist;
    trackAlbum.textContent = `${track.album}`;
    trackDuration.textContent = `⏱ ${formatDuration(track.durationMs)}`;
    trackLink.href = track.spotifyUrl;

    if (track.previewUrl) {
        const previewAudio = new Audio();
        previewAudio.crossOrigin = 'anonymous';
        previewAudio.src = track.previewUrl;
        currentAudio = previewAudio;
        previewAudio.onended = () => {
            if (currentAudio !== previewAudio) return;
            previewAudio.currentTime = 0;
            isPlaying = false;
            previewProgress.style.transform = 'scaleX(0)';
            stopPreviewVisualizer();
            updatePlayIcon(false);
        };
        previewAudio.ontimeupdate = () => {
            if (currentAudio === previewAudio && previewAudio.duration) {
                const ratio = Math.max(0, Math.min(1, previewAudio.currentTime / previewAudio.duration));
                previewProgress.style.transform = `scaleX(${ratio.toFixed(4)})`;
            }
        };
        coverOverlay.hidden = false;
    } else {
        coverOverlay.hidden = true;
    }

    resultSection.hidden = false;

    showArtistInfo(track.artistInfo);
}

function showCollection(collection) {
    currentCollection = collection;
    collectionTitle.textContent = collection.title;
    collectionType.textContent = translations[currentLang][collection.type] || collection.type;
    collectionCover.src = collection.coverUrl || '';
    collectionCover.hidden = !collection.coverUrl;
    collectionCoverWrap.hidden = !collection.coverUrl;
    collectionCover.alt = `${collection.title} cover`;
    collectionTrackCount.textContent = `${collection.tracks.length} ${translations[currentLang].tracks}`;
    collectionSpotifyLink.href = collection.spotifyUrl || '#';
    collectionTrackList.replaceChildren();

    collection.tracks.forEach((track, index) => {
        const row = document.createElement('li');
        const number = document.createElement('span');
        number.className = 'collection-track-number';
        number.textContent = `${index + 1}.`;
        const details = document.createElement('div');
        details.className = 'collection-track-details';
        const title = document.createElement('span');
        title.className = 'collection-track-title';
        title.textContent = track.title;
        const artist = document.createElement('span');
        artist.className = 'collection-track-artist';
        artist.textContent = track.artist;
        details.append(title, artist);
        row.append(number, details);

        const actions = document.createElement('div');
        actions.className = 'collection-track-actions';
        if (track.durationMs) {
            const duration = document.createElement('span');
            duration.className = 'collection-track-duration';
            duration.textContent = formatDuration(track.durationMs);
            actions.append(duration);
        }

        const downloadButton = document.createElement('button');
        downloadButton.type = 'button';
        downloadButton.className = 'collection-track-download';
        downloadButton.dataset.i18nTitle = 'downloadTrack';
        downloadButton.dataset.trackTitle = track.title;
        downloadButton.title = translations[currentLang].downloadTrack;
        downloadButton.setAttribute('aria-label', `${translations[currentLang].downloadTrack}: ${track.title}`);
        downloadButton.disabled = !track.spotifyUrl;
        downloadButton.innerHTML = '<svg width="16" height="16" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="M21 15v4a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2v-4"/><polyline points="7 10 12 15 17 10"/><line x1="12" y1="15" x2="12" y2="3"/></svg>';
        downloadButton.addEventListener('click', () => downloadCollectionTrack(track, downloadButton));
        actions.append(downloadButton);
        row.append(actions);
        collectionTrackList.append(row);
    });

    collectionSection.hidden = false;
    if (collection.type?.toLowerCase() === 'playlist') {
        showPlaylistCreators(collection.creatorInfos, collection.spotifyUrl);
    } else {
        showArtistInfo(collection.artistInfo);
    }
}

function refreshDynamicTranslations() {
    updateFormatUI();
    if (!currentCollection) return;

    collectionType.textContent = translations[currentLang][currentCollection.type] || currentCollection.type;
    collectionTrackCount.textContent = `${currentCollection.tracks.length} ${translations[currentLang].tracks}`;
    if (currentCollection.type?.toLowerCase() === 'playlist') {
        showPlaylistCreators(currentCollection.creatorInfos, currentCollection.spotifyUrl);
    }
    collectionTrackList.querySelectorAll('.collection-track-download').forEach(button => {
        button.setAttribute('aria-label', `${translations[currentLang].downloadTrack}: ${button.dataset.trackTitle}`);
    });
}

function safeFilenamePart(value) {
    return (value || '').replace(/[<>:"/\\|?*\u0000-\u001F]/g, '_').trim() || 'Unknown';
}

async function downloadCollectionTrack(track, button) {
    const format = selectedFormat;
    button.disabled = true;
    button.classList.add('is-loading');
    button.innerHTML = '<svg class="spinner" width="16" height="16" viewBox="0 0 24 24" aria-hidden="true"><circle cx="12" cy="12" r="10" stroke="currentColor" stroke-width="3" fill="none" stroke-dasharray="30 70" stroke-linecap="round"/></svg>';
    hideError();

    try {
        const response = await fetch('/api/download', {
            method: 'POST',
            headers: { 'Content-Type': 'application/json' },
            body: JSON.stringify({ url: track.spotifyUrl, format, quality: selectedQuality }),
        });

        if (!response.ok) {
            const data = await response.json().catch(() => ({}));
            showError(translateError(data.error || data.detail, translations[currentLang].errDl));
            return;
        }

        const blob = await response.blob();
        const filename = `${safeFilenamePart(track.artist)} - ${safeFilenamePart(track.title)}.${format}`;
        downloadBlob(blob, filename);
        showDownloadNotification(filename);
    } catch {
        showError(translations[currentLang].errDlGeneric);
    } finally {
        button.disabled = false;
        button.classList.remove('is-loading');
        button.innerHTML = '<svg width="16" height="16" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="M21 15v4a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2v-4"/><polyline points="7 10 12 15 17 10"/><line x1="12" y1="15" x2="12" y2="3"/></svg>';
    }
}

function showArtistInfo(artistInfo) {
    if (!artistInfo) {
        artistSection.hidden = true;
        return;
    }

    setArtistAvatar(artistInfo.avatarUrl, artistInfo.name);
    artistName.textContent = artistInfo.name;
    artistDescription.textContent = artistInfo.description || '';
    artistLink.href = artistInfo.spotifyUrl || '#';
    artistLink.hidden = !artistInfo.spotifyUrl;
    artistLinkLabel.textContent = translations[currentLang].artistProfile;
    artistSection.hidden = false;
}

function showPlaylistCreators(creators, playlistUrl) {
    if (!creators?.length) {
        artistSection.hidden = true;
        return;
    }

    const primaryCreator = creators[0];
    setArtistAvatar(primaryCreator.avatarUrl, primaryCreator.name);
    artistName.textContent = creators.map(creator => creator.name).join(', ');
    artistDescription.textContent = '';
    artistLink.href = creators.length === 1 && primaryCreator.spotifyUrl ? primaryCreator.spotifyUrl : playlistUrl || '#';
    artistLink.hidden = creators.length > 1 || !primaryCreator.spotifyUrl;
    artistLinkLabel.textContent = translations[currentLang][creators.length > 1 ? 'playlistCreators' : 'playlistCreator'];
    artistSection.hidden = false;
}

function setArtistAvatar(avatarUrl, name) {
    const initial = name?.trim().charAt(0).toLocaleUpperCase() || '?';
    artistAvatarWrap.dataset.initial = initial;
    artistAvatar.alt = `${name || ''} — avatar`;
    artistAvatarWrap.hidden = false;
    artistAvatar.hidden = !avatarUrl;
    artistAvatarWrap.classList.toggle('is-placeholder', !avatarUrl);

    if (avatarUrl) {
        artistAvatar.onerror = () => {
            artistAvatar.hidden = true;
            artistAvatarWrap.classList.add('is-placeholder');
        };
        artistAvatar.onload = () => artistAvatarWrap.classList.remove('is-placeholder');
        artistAvatar.src = avatarUrl;
    } else {
        artistAvatar.removeAttribute('src');
        artistAvatar.onerror = null;
        artistAvatar.onload = null;
    }
}

function hideResult() {
    closeAllFormatMenus();
    resultSection.hidden = true;
    artistSection.hidden = true;
    collectionSection.hidden = true;
    currentCollection = null;
}

updateFormatUI();

function formatDuration(ms) {
    const totalSeconds = Math.floor(ms / 1000);
    const minutes = Math.floor(totalSeconds / 60);
    const seconds = totalSeconds % 60;
    return `${minutes}:${seconds.toString().padStart(2, '0')}`;
}

// GitHub repository stars counter
(async () => {
    try {
        localStorage.removeItem('spotget_vid');
    } catch {
        // Ignore storage restrictions
    }

    try {
        const res = await fetch('/api/github-stars');
        if (!res.ok) return;
        const data = await res.json();
        const el = document.getElementById('githubStarsCount');
        if (el && typeof data.stars === 'number') {
            el.textContent = data.stars.toLocaleString();
            el.classList.add('animate');
        }
    } catch {
        // Silently ignore — badge will stay with "—"
    }
})();

// Crypto donate modal
(() => {
    const donateBtn = document.getElementById('donateBtn');
    const donateModal = document.getElementById('donateModal');
    const donateCloseBtn = document.getElementById('donateCloseBtn');
    if (!donateBtn || !donateModal) return;

    let closeTimer = null;
    let openFrame = null;
    const copyTimers = new WeakMap();

    function openDonateModal() {
        closeAllFormatMenus();
        if (closeTimer) {
            window.clearTimeout(closeTimer);
            closeTimer = null;
        }
        if (openFrame) {
            cancelAnimationFrame(openFrame);
            openFrame = null;
        }

        const wasHidden = donateModal.hidden;
        donateModal.hidden = false;
        donateBtn.setAttribute('aria-expanded', 'true');

        if (wasHidden && !prefersReducedMotion) {
            void donateModal.offsetWidth;
        }

        const activate = () => {
            openFrame = null;
            if (donateBtn.getAttribute('aria-expanded') !== 'true') return;
            donateModal.classList.add('is-open');
            if (donateCloseBtn) donateCloseBtn.focus();
        };

        if (!wasHidden || prefersReducedMotion) activate();
        else openFrame = requestAnimationFrame(activate);
    }

    function closeDonateModal(restoreFocus = true) {
        if (openFrame) {
            cancelAnimationFrame(openFrame);
            openFrame = null;
        }
        if (donateBtn.getAttribute('aria-expanded') !== 'true' && donateModal.hidden) return;

        donateBtn.setAttribute('aria-expanded', 'false');
        donateModal.classList.remove('is-open');
        if (closeTimer) window.clearTimeout(closeTimer);

        const finishClose = () => {
            closeTimer = null;
            if (!donateModal.classList.contains('is-open')) donateModal.hidden = true;
        };

        if (prefersReducedMotion) finishClose();
        else closeTimer = window.setTimeout(finishClose, 190);

        if (restoreFocus) donateBtn.focus();
    }

    async function copyToClipboard(text) {
        if (navigator.clipboard && window.isSecureContext) {
            await navigator.clipboard.writeText(text);
            return;
        }

        const textarea = document.createElement('textarea');
        textarea.value = text;
        textarea.setAttribute('readonly', '');
        textarea.style.position = 'fixed';
        textarea.style.opacity = '0';
        document.body.appendChild(textarea);
        textarea.select();
        const copied = document.execCommand('copy');
        textarea.remove();
        if (!copied) throw new Error('Copy failed');
    }

    donateBtn.addEventListener('click', () => {
        if (donateBtn.getAttribute('aria-expanded') === 'true') closeDonateModal(false);
        else openDonateModal();
    });

    donateModal.querySelectorAll('[data-donate-close]').forEach(el => {
        el.addEventListener('click', () => closeDonateModal(true));
    });

    donateModal.querySelectorAll('.wallet-copy-btn').forEach(button => {
        button.addEventListener('click', async () => {
            const address = button.dataset.copyAddress;
            const label = button.querySelector('.wallet-copy-label');
            if (!address) return;

            try {
                await copyToClipboard(address);
            } catch {
                return;
            }

            const prevTimer = copyTimers.get(button);
            if (prevTimer) window.clearTimeout(prevTimer);

            button.classList.add('is-copied');
            if (label) label.textContent = translations[currentLang].copied || 'Copied';

            copyTimers.set(button, window.setTimeout(() => {
                button.classList.remove('is-copied');
                if (label) label.textContent = translations[currentLang].copy || 'Copy';
            }, 1800));
        });
    });

    document.addEventListener('keydown', (e) => {
        if (e.key === 'Escape' && !donateModal.hidden) {
            closeDonateModal(true);
        }
    });
})();
