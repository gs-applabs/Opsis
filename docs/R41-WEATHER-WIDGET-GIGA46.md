# R4.1 GIGA 46A — Weather and widget data truth

PASS45D exact standard CI 4/4 passed; previous design failures remain historical. Existing WeatherHub and WebView/native widget weather cache are retained. The former direct async call could bypass the WebView single-flight guard; both now share one bounded task per rounded point, max four in flight, max eight retry keys, one-minute failure cooldown, no new timers. Coordinates are validated and rounded on legacy paths as on canonical providers. Fallback observation timestamps are not invented. The native and web overlay freshness labels distinguish fetch time and unknown observation, mark invalid future timestamps and retain explicit stale labels. Legacy numerical observations checked for plausible bounds. Existing provider cache policy remains; no assertion of full provider compliance or physical visual acceptance. References in the design register. New exact CI pending.

## GIGA 46B — Studio scene lifecycle and honest preview

Existing 30 Studio scenes share the same GPU owner. Release shader/program, buffer, texture and pending image on mode switch, pause and pagehide, then shrink offscreen canvas. Reinitialize on demand; keep poster fallback. Texture dimensions checked against GPU limit and 40MP, failed upload uses existing procedural scene. Gallery respects OPSIS reduced effects, distinguishes illustrative native thumbnails and unavailable artwork. No new visual assets, shader redesign or physical certification. Headless regression and CI pending.

## GIGA 46C — native Weather widget and provider admission

Native widget clears prior-city data immediately, rejects old-coordinate results, exposes full text to accessibility and treats cached stale observations as retryable using the existing interval. Canonical Open-Meteo requires actual time, code and wind, rather than fabricating current clear/calm. Shared WeatherHub initializes once even when different locations first request in parallel; optional meteorological values receive finite/range checks. Existing 30 Studio scenes and weather catalogs unchanged. Fresh CI pending.

PASS47A: plugin compatibility run 50532854907 failed on two Node fixtures: new poster fixture omitted studio-landscapes dependency; existing WebGL mock lacked MAX_TEXTURE_SIZE/getError. Correct fixtures to model actual browser load order and GPU API, retain context-loss tests, add release idempotence/reacquisition and oversize texture tests. No production renderer behavior changed by this correction.
