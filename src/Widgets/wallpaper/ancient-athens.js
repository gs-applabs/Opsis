(() => {
    const phases = { Night: 'night', Golden: 'golden', Day: 'day', Blue: 'blue' };
    const time = new Intl.DateTimeFormat('en-GB', {
        timeZone: 'Europe/Athens', hourCycle: 'h23', hour: 'numeric', minute: 'numeric', second: 'numeric'
    });
    const localMinutes = date => {
        const parts = Object.fromEntries(time.formatToParts(date).map(part => [part.type, part.value]));
        return Number(parts.hour) * 60 + Number(parts.minute) + Number(parts.second) / 60;
    };
    const calendar = new Intl.DateTimeFormat('en-CA', {
        timeZone: 'Europe/Athens', year: 'numeric', month: 'numeric', day: 'numeric'
    });
    const radians = Math.PI / 180;
    let cachedDay, sunrise, sunset;
    function sunTimes(date) {
        const { year, month, day: dayOfMonth } = Object.fromEntries(
            calendar.formatToParts(date).map(part => [part.type, Number(part.value)]));
        const midnight = Date.UTC(year, month - 1, dayOfMonth);
        if (midnight === cachedDay) return;
        cachedDay = midnight;
        const day = (midnight - Date.UTC(year, 0, 1)) / 86400000;
        const g = 2 * Math.PI * day / ((Date.UTC(year + 1, 0, 1) - Date.UTC(year, 0, 1)) / 86400000);
        const equation = 229.18 * (0.000075 + 0.001868 * Math.cos(g) - 0.032077 * Math.sin(g) -
            0.014615 * Math.cos(2 * g) - 0.040849 * Math.sin(2 * g));
        const declination = 0.006918 - 0.399912 * Math.cos(g) + 0.070257 * Math.sin(g) -
            0.006758 * Math.cos(2 * g) + 0.000907 * Math.sin(2 * g) -
            0.002697 * Math.cos(3 * g) + 0.00148 * Math.sin(3 * g);
        const latitude = 37.9715 * radians;
        const hourAngle = Math.acos(Math.cos(90.833 * radians) / (Math.cos(latitude) * Math.cos(declination)) -
            Math.tan(latitude) * Math.tan(declination)) / radians;
        const noon = 720 - 4 * 23.7257 - equation;
        sunrise = localMinutes(new Date(cachedDay + (noon - 4 * hourAngle) * 60000));
        sunset = localMinutes(new Date(cachedDay + (noon + 4 * hourAngle) * 60000));
    }
    function phaseAt(date, selection = 'Auto') {
        if (Object.hasOwn(phases, selection)) return { from: phases[selection], to: phases[selection], blend: 0 };
        sunTimes(date);
        const keyframes = [[0, 'night'], [sunrise - 55, 'night'], [sunrise - 22, 'blue'],
            [sunrise + 12, 'golden'], [sunrise + 67, 'day'], [sunset - 64, 'day'],
            [sunset - 10, 'golden'], [sunset + 26, 'blue'], [sunset + 70, 'night'], [1440, 'night']];
        const minute = localMinutes(date);
        const i = keyframes.findIndex(([at]) => minute < at);
        const [[start, from], [end, to]] = [keyframes[i - 1], keyframes[i]];
        const t = (minute - start) / (end - start);
        return { from, to, blend: from === to ? 0 : t * t * (3 - 2 * t) };
    }
    const cache = new Map();
    let lastFrame, blended, blendedContext, darkAcropolis, darkAcropolisKey = '', lastDrawAt = 0;
    let skyMask, skyMaskKey = '', foreground, foregroundKey = '';
    // Sky outline of the bundled day photograph (512 columns, rows from the top; measured on the image, 2 rows of margin). The automatic detector cannot follow this deep-blue gradient sky, so without it only a strip of sky was removed and the clouds/stars/birds never showed.
    const SKY_OUTLINE = { width: 512, height: 286, rows: [64,64,64,64,64,64,64,64,64,64,64,64,64,64,64,64,65,65,65,65,65,66,66,66,66,66,66,66,65,65,65,65,64,64,64,64,64,64,64,64,64,64,64,64,64,64,64,64,64,64,64,64,64,64,64,64,64,64,64,65,65,65,65,65,65,66,66,66,66,67,67,67,67,67,67,68,68,68,68,68,68,68,68,68,68,68,68,68,68,68,68,68,69,69,69,69,69,69,70,70,70,70,71,71,71,71,71,71,71,71,71,71,71,71,72,72,73,73,73,73,73,73,73,73,73,73,74,74,74,73,73,73,73,72,72,72,72,72,72,72,72,72,72,72,72,72,72,73,73,73,73,73,74,74,74,74,74,74,75,75,75,75,75,75,75,75,75,74,74,74,74,73,73,73,73,73,73,73,73,73,73,73,73,73,74,74,74,74,74,74,75,75,75,75,75,75,75,75,75,74,74,74,74,75,75,75,75,74,74,74,74,74,74,74,74,74,74,74,73,73,73,73,73,74,74,74,74,74,75,75,75,75,75,75,75,75,76,76,76,76,73,73,73,76,76,76,77,77,77,77,78,78,78,78,78,78,78,74,74,74,74,74,74,73,73,73,72,72,72,72,71,71,71,70,70,70,67,67,67,70,70,70,70,70,70,70,70,70,70,70,70,70,70,70,70,70,70,70,70,70,70,70,70,70,70,70,70,70,70,70,70,70,68,68,68,71,71,72,72,72,73,73,73,73,74,74,74,74,74,75,75,77,78,78,78,78,78,78,78,78,78,78,78,78,78,78,78,78,78,78,78,78,78,78,78,78,78,78,78,78,78,77,77,77,76,76,76,76,75,75,75,75,75,75,75,75,75,75,75,75,75,75,75,76,76,76,76,76,76,75,75,75,75,74,74,74,73,73,73,73,73,72,72,72,72,72,71,71,71,71,71,71,71,71,71,71,71,71,71,72,72,72,72,71,71,71,71,72,72,72,72,72,72,72,73,73,73,73,73,73,73,73,73,73,73,73,73,73,73,73,73,73,73,73,73,73,73,72,72,72,72,71,71,71,70,70,70,70,70,69,69,69,69,69,69,69,69,69,69,69,69,69,70,70,70,70,70,70,70,70,70,70,70,70,70,70,70,70,69,69,69,69,68,68,68,68,68,67,67,67,67,67] };
    const atlas = (image, width, height) => {
        const scale = Math.max(width / image.naturalWidth, height / image.naturalHeight);
        const w = image.naturalWidth * scale, h = image.naturalHeight * scale;
        return { x: (width - w) / 2, y: (height - h) / 2, w, h };
    };
    function cover(g, image, width, height) {
        const b = atlas(image, width, height);
        g.drawImage(image, b.x, b.y, b.w, b.h);
    }
    // Night panoramas have some baked-in artificial lamps on the sacred plateau.
    // Repaint only the Acropolis silhouette with night-graded daylight texture;
    // retaining naturally lit streets in the surrounding city.
    function acropolisPatch(dayImage, width, height) {
        const key = [dayImage.src,width,height].join('|');
        if (darkAcropolisKey === key) return darkAcropolis;
        darkAcropolisKey = key;
        // Keep the monument at the actual canvas sampling resolution. Allocate only
        // its clipped bounding box plus feather margin, not two full 4K surfaces.
        const b = atlas(dayImage, width, height);
        const silhouette = [
            // hugs the plateau outline of the 16:9 frame (sky, sea and the statue/temple gaps stay outside, so no dark box shows against the night sky)
            [.215,.505],[.245,.470],[.268,.405],[.272,.390],[.312,.388],
            [.312,.356],[.345,.328],[.380,.320],[.434,.324],[.446,.345],
            [.462,.345],[.466,.285],[.474,.278],[.482,.290],[.484,.345],
            [.506,.346],[.510,.286],[.575,.256],[.642,.284],[.646,.345],
            [.676,.322],[.700,.312],[.722,.322],[.726,.355],[.748,.368],
            [.766,.385],[.790,.480],[.810,.509],[.709,.565],[.612,.566],
            [.525,.611],[.401,.606],[.287,.551]
        ];
        const points = silhouette.map(([x,y])=>[b.x+x*b.w,b.y+y*b.h]);
        const blur = Math.max(4, Math.round(width * .007));
        const margin = 4*blur;
        const x = Math.max(0,Math.floor(Math.min(...points.map(p=>p[0]))-margin));
        const y = Math.max(0,Math.floor(Math.min(...points.map(p=>p[1]))-margin));
        const right = Math.min(width,Math.ceil(Math.max(...points.map(p=>p[0]))+margin));
        const bottom = Math.min(height,Math.ceil(Math.max(...points.map(p=>p[1]))+margin));
        const pw = right-x, ph = bottom-y;
        if (pw <= 0 || ph <= 0) { darkAcropolis = null; return null; }
        const overlay = document.createElement('canvas');
        overlay.width = pw; overlay.height = ph;
        const painter = overlay.getContext('2d');
        if (!painter) { darkAcropolis = null; return null; }
        painter.imageSmoothingEnabled = true; painter.imageSmoothingQuality = 'high';
        painter.filter = 'brightness(0.34) saturate(0.55) contrast(0.95) sepia(0.15) hue-rotate(185deg)';
        painter.drawImage(dayImage,b.x-x,b.y-y,b.w,b.h);
        painter.filter = 'none';
        const mask = document.createElement('canvas');
        mask.width = pw; mask.height = ph;
        const mc = mask.getContext('2d');
        if (!mc) { darkAcropolis = null; return null; }
        mc.filter = 'blur(' + blur + 'px)';
        mc.fillStyle = 'white'; mc.beginPath();
        points.forEach(([px,py],i) => i ? mc.lineTo(px-x,py-y) : mc.moveTo(px-x,py-y));
        mc.closePath(); mc.fill();
        painter.globalCompositeOperation = 'destination-in';
        painter.drawImage(mask,0,0);
        painter.globalCompositeOperation = 'source-over';
        darkAcropolis = {image:overlay,x,y};
        return darkAcropolis;
    }
    function load(name, highResolution) {
        // Prefer WebP at both sizes; keep legacy JPEGs as a backwards-compatible
        // fallback so upgrades never blank a built-in wallpaper.
        const files = highResolution
            ? [name + '-4k.webp', name + '.webp', name + '.jpg']
            : [name + '.webp', name + '.jpg'];
        function attempt(index) {
            if (index >= files.length) return Promise.resolve(null);
            const image = new Image();
            image.src = 'ancient-athens/' + files[index];
            let ready;
            try { ready = typeof image.decode === 'function' ? image.decode() :
                new Promise((resolve,reject) => { image.onload=resolve; image.onerror=reject; }); }
            catch { return attempt(index + 1); }
            return Promise.resolve(ready).then(() => image, () => attempt(index + 1));
        }
        return attempt(0);
    }
    function frames(width, height, date, selection) {
        const state = phaseAt(date, selection);
        // Select the original only when it can cover the canvas at its native resolution.
        // Prefer downsampling the sharper source on ordinary laptop displays.
        const highResolution = width >= 1280 || height >= 720;
        const wanted = new Set([state.from, state.to]);
        wanted.add('day'); // stable skyline reference for the shared Weather renderer
        for (const [name, frame] of cache)
            if (!wanted.has(name) || frame.highResolution !== highResolution) cache.delete(name);
        for (const name of wanted) {
            if (cache.has(name)) continue;
            const frame = { highResolution, image: null };
            frame.ready = load(name, highResolution).then(image => { frame.image = image; });
            cache.set(name, frame);
        }
        return { ...state, base: cache.get(state.from), overlay: cache.get(state.to), daylight: cache.get('day') };
    }
    function prepare(width, height, selection) {
        const { base, overlay, daylight } = frames(width, height, new Date(), selection);
        return Promise.all([base.ready, overlay.ready, daylight?.ready].filter(Boolean));
    }
    function release() {
        cache.clear();
        lastFrame = null;
        blended = blendedContext = darkAcropolis = null;
        darkAcropolisKey = '';
        lastDrawAt = 0;
        skyMask = foreground = null; skyMaskKey = foregroundKey = '';
        window.OpsisAncientAthensFx?.clear();
    }
    function setWeather(data) { return window.OpsisAncientAthensFx?.setWeather(data) ?? false; }
    function draw(ctx, width, height, selection, force = false, options = {}) {
        const date = options.now instanceof Date ? options.now : new Date();
        const { base, overlay, daylight, blend, from, to } = frames(width, height, date, selection);
        const primary = base.image || overlay.image;
        if (!primary) return false;
        if (!blended || blended.width !== width || blended.height !== height) {
            blended = document.createElement('canvas');
            blended.width = width; blended.height = height;
            blendedContext = blended.getContext('2d');
            lastFrame = null;
        }
        if (!blendedContext) return false;
        const key=[width,height,primary.src,base.image?.src,overlay.image?.src,
            daylight?.image?.src,Math.round(blend*300),from,to].join('|');
        if (force || lastFrame !== key) {
            const g = blendedContext;
            g.save();g.setTransform(1,0,0,1,0,0);
            g.clearRect(0,0,width,height);
            g.imageSmoothingEnabled = true;g.imageSmoothingQuality='high';
            function phase(image, name, opacity) {
                if (!image || opacity <= 0) return;
                g.globalAlpha = opacity;
                cover(g,image,width,height);
                if (name === 'night' && daylight?.image) {
                    const patch=acropolisPatch(daylight.image,width,height);
                    if(patch) { g.globalAlpha=opacity;g.drawImage(patch.image,patch.x,patch.y); }
                }
            }
            if (base.image && overlay.image && base.image !== overlay.image) {
                phase(base.image,from,1);
                phase(overlay.image,to,blend);
            } else {
                const frame=primary===base.image?from:to;
                phase(primary,frame,1);
            }
            g.restore();
            lastFrame = key;
        }
        // In the common Weather pipeline the photographs supply ONLY the foreground.
        // The original sky (including any baked moon) is removed, not overpainted.
        if (options.sharedWeather) {
            const reference = daylight?.image;
            if (!reference || !window.OpsisSkyMask) return false;
            if (skyMaskKey !== reference.src) {
                skyMaskKey = reference.src; skyMask = null; foregroundKey = '';
                try {
                    const coarse = window.OpsisSkyMask.detect(reference, reference.src, SKY_OUTLINE);
                    skyMask = coarse && (window.OpsisSkyMask.refinePhotoSky?.(reference, coarse) || coarse);
                } catch { /* an invalid mask must not erase the monument */ }
            }
            if (!skyMask) return false;
            if (!foreground || foreground.width !== width || foreground.height !== height) {
                foreground = document.createElement('canvas');
                foreground.width = width; foreground.height = height; foregroundKey = '';
            }
            const horizon = options.horizon ?? height;
            const weather = options.weather || {};
            const shade = Math.round(Math.min(.30, (weather.cloud || 0)*.12 + (weather.storm || 0)*.18)*32)/32;
            const fk = key + '|' + horizon + '|' + shade;
            if (foregroundKey !== fk) {
                const g = foreground.getContext('2d');
                if (!g) return false;
                g.clearRect(0,0,width,height);
                g.drawImage(blended,0,0);
                if (shade > 0) {
                    g.globalCompositeOperation='source-atop';
                    g.fillStyle='rgba(38,49,69,'+shade+')';g.fillRect(0,0,width,height);
                }
                g.save();g.beginPath();g.rect(0,0,width,horizon);g.clip();
                g.globalCompositeOperation='destination-out';
                const b=atlas(reference,width,height);
                g.drawImage(skyMask,b.x,b.y,b.w,b.h);
                g.restore();g.globalCompositeOperation='source-over';
                foregroundKey=fk;
            }
            ctx.drawImage(foreground,0,0);
            return true;
        }
        ctx.save();ctx.setTransform(1,0,0,1,0,0);
        ctx.globalCompositeOperation='source-over';ctx.globalAlpha=1;
        ctx.drawImage(blended,0,0);
        sunTimes(date);
        const now=date.getTime();
        const dt=lastDrawAt ? Math.max(0,Math.min(1,(now-lastDrawAt)/1000)) : .04;
        lastDrawAt=now;
        if (!options.noEffects) window.OpsisAncientAthensFx?.render(ctx,width,height,{
            date,minutes:localMinutes(date),sr:sunrise,ss:sunset,
            selection,reducedMotion:options.reducedMotion===true,
            lowPower:options.lowPower===true,delta:dt
        });
        ctx.restore();
        return true;
    }
    window.OpsisAncientAthens = { phaseAt, prepare, release, setWeather, draw };
})();
