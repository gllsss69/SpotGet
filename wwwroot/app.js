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
    const revealTargets = document.querySelectorAll('.info-card, .usage-steps li');
    const revealObserver = new IntersectionObserver(entries => {
        entries.forEach(entry => {
            if (!entry.isIntersecting) return;
            entry.target.classList.add('is-visible');
            revealObserver.unobserve(entry.target);
        });
    }, { threshold: 0.12, rootMargin: '0px 0px -24px 0px' });

    revealTargets.forEach((element, index) => {
        element.classList.add('scroll-reveal');
        element.style.setProperty('--reveal-delay', `${Math.min(index % 6, 4) * 80}ms`);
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
let visualizerLevels = Array(visualizerBarCount).fill(0.025);
let lastVisualizerFrameTime = 0;

function connectPreviewVisualizer(audio) {
    const AudioContextClass = window.AudioContext || window.webkitAudioContext;
    if (prefersReducedMotion || !visualizerBars.length || !AudioContextClass) return false;

    try {
        if (!audioContext) {
            audioContext = new AudioContextClass();
            audioAnalyser = audioContext.createAnalyser();
            audioAnalyser.fftSize = 1024;
            audioAnalyser.smoothingTimeConstant = 0.84;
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

function startPreviewVisualizer() {
    if (!audioAnalyser || visualizerAnimationFrame !== null) return;
    document.body.classList.add('audio-preview-playing');

    const renderFrame = timestamp => {
        if (!audioAnalyser || !currentAudio || currentAudio.paused) {
            stopPreviewVisualizer();
            return;
        }

        audioAnalyser.getByteFrequencyData(frequencyData);
        const binCount = frequencyData.length;
        const deltaTime = lastVisualizerFrameTime
            ? Math.min(timestamp - lastVisualizerFrameTime, 50)
            : 16.67;
        lastVisualizerFrameTime = timestamp;

        visualizerBars.forEach((bar, index) => {
            const { start, end } = frequencyBands[index];
            let sum = 0;
            for (let bin = start; bin < Math.min(end, binCount); bin++) sum += frequencyData[bin];
            const average = sum / Math.max(1, Math.min(end, binCount) - start);
            const targetLevel = 0.025 + (average / 255) * 0.78;
            const responseTime = targetLevel > visualizerLevels[index] ? 110 : 210;
            const blend = 1 - Math.exp(-deltaTime / responseTime);
            visualizerLevels[index] += (targetLevel - visualizerLevels[index]) * blend;
            bar.style.setProperty('--audio-level', visualizerLevels[index].toFixed(3));
        });

        visualizerAnimationFrame = requestAnimationFrame(renderFrame);
    };

    lastVisualizerFrameTime = 0;
    visualizerAnimationFrame = requestAnimationFrame(renderFrame);
}

function stopPreviewVisualizer() {
    if (visualizerAnimationFrame !== null) {
        cancelAnimationFrame(visualizerAnimationFrame);
        visualizerAnimationFrame = null;
    }
    document.body.classList.remove('audio-preview-playing');
    lastVisualizerFrameTime = 0;
    visualizerLevels.fill(0.025);
    visualizerBars.forEach(bar => bar.style.setProperty('--audio-level', '0.025'));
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

    setCollectionDownloadLoading(true);
    hideError();
    try {
        const startResponse = await fetch('/api/download-collection', {
            method: 'POST',
            headers: { 'Content-Type': 'application/json', 'Accept': 'application/json' },
            body: JSON.stringify({ url }),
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

    setDownloadLoading(true);
    hideError();

    try {
        const response = await fetch('/api/download', {
            method: 'POST',
            headers: { 'Content-Type': 'application/json' },
            body: JSON.stringify({ url }),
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

        let filename = `${trackArtist.textContent} - ${trackTitle.textContent}.mp3`;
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
    previewProgress.style.width = '0%';
    updatePlayIcon(false);
}

// Helpers

function setDownloadLoading(on) {
    downloadBtn.disabled = on;
    dlText.hidden = on;
    dlLoader.hidden = !on;
    if (on) {
        downloadProgressLabel.textContent = translations[currentLang].downloadPreparing;
        setProgress(downloadProgressTrack, downloadProgressFill, null, downloadProgressLabel.textContent);
    }
}

function setCollectionDownloadLoading(on) {
    downloadCollectionBtn.disabled = on;
    collectionDlText.hidden = on;
    collectionDlLoader.hidden = !on;
    collectionDlProgress.textContent = on ? translations[currentLang].collectionPreparing : '';
    if (on) setProgress(collectionProgressTrack, collectionProgressFill, null, collectionDlProgress.textContent);
}

function setProgress(track, fill, percent, label) {
    track.classList.toggle('is-indeterminate', percent === null);
    if (percent === null) {
        fill.style.width = '';
        track.removeAttribute('aria-valuenow');
    } else {
        const bounded = Math.max(0, Math.min(100, percent));
        fill.style.width = `${bounded}%`;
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
    downloadNotification.classList.remove('is-hiding');
    downloadNotificationMessage.textContent = translations[currentLang].downloadStarted.replace('{filename}', filename);
    downloadNotification.hidden = false;
    downloadNotificationTimeout = window.setTimeout(() => {
        downloadNotification.classList.add('is-hiding');
        downloadNotificationHideTimeout = window.setTimeout(() => {
            downloadNotification.hidden = true;
            downloadNotification.classList.remove('is-hiding');
        }, 180);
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
            previewProgress.style.width = '0%';
            stopPreviewVisualizer();
            updatePlayIcon(false);
        };
        previewAudio.ontimeupdate = () => {
            if (currentAudio === previewAudio && previewAudio.duration) {
                const percent = (previewAudio.currentTime / previewAudio.duration) * 100;
                previewProgress.style.width = `${percent}%`;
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
    button.disabled = true;
    button.classList.add('is-loading');
    button.innerHTML = '<svg class="spinner" width="16" height="16" viewBox="0 0 24 24" aria-hidden="true"><circle cx="12" cy="12" r="10" stroke="currentColor" stroke-width="3" fill="none" stroke-dasharray="30 70" stroke-linecap="round"/></svg>';
    hideError();

    try {
        const response = await fetch('/api/download', {
            method: 'POST',
            headers: { 'Content-Type': 'application/json' },
            body: JSON.stringify({ url: track.spotifyUrl }),
        });

        if (!response.ok) {
            const data = await response.json().catch(() => ({}));
            showError(translateError(data.error || data.detail, translations[currentLang].errDl));
            return;
        }

        const blob = await response.blob();
        const filename = `${safeFilenamePart(track.artist)} - ${safeFilenamePart(track.title)}.mp3`;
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
    resultSection.hidden = true;
    artistSection.hidden = true;
    collectionSection.hidden = true;
    currentCollection = null;
}

function formatDuration(ms) {
    const totalSeconds = Math.floor(ms / 1000);
    const minutes = Math.floor(totalSeconds / 60);
    const seconds = totalSeconds % 60;
    return `${minutes}:${seconds.toString().padStart(2, '0')}`;
}

// Visitor counter
(async () => {
    try {
        // Отримуємо або генеруємо унікальний ID для цього браузера
        let vid = localStorage.getItem('spotget_vid');
        if (!/^[0-9a-f]{8}-[0-9a-f]{4}-[1-8][0-9a-f]{3}-[89ab][0-9a-f]{3}-[0-9a-f]{12}$/i.test(vid || '')) {
            // Генеруємо UUID, який сервер може перевірити без зберігання довільних значень.
            vid = window.crypto && window.crypto.randomUUID
                ? window.crypto.randomUUID()
                : 'xxxxxxxx-xxxx-4xxx-yxxx-xxxxxxxxxxxx'.replace(/[xy]/g, char => {
                    const random = Math.random() * 16 | 0;
                    return (char === 'x' ? random : (random & 0x3 | 0x8)).toString(16);
                });
            localStorage.setItem('spotget_vid', vid);
        }

        const res = await fetch(`/api/visitors?vid=${encodeURIComponent(vid)}`, { method: 'POST' });
        const data = await res.json();
        const el = document.getElementById('visitorCount');
        if (el && data.count !== undefined) {
            el.textContent = data.count.toLocaleString();
            el.classList.add('animate');
        }
    } catch {
        // Silently ignore — badge will stay with "—"
    }
})();
