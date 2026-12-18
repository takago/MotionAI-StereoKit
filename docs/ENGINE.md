# Engine connection

The SDK targets the REST/SSE contract in VRM-Motion-Engine and follows MotionAI-Unity v0.4.6's API approach. No server changes are required for this stage.

## Configuration

Copy `engine.example.json` to `engine.json` in the repository root, set `baseUrl` and `apiKey`, and set permissions to 600. A base URL may include a reverse proxy prefix or `/v1`; known endpoint suffixes are normalized. No key is shown in the UI. The app loads config at launch; `--config FILE` selects another file. Environment variables `MOTION_API_BASE_URL` and `MOTION_API_KEY`, when set, override the respective JSON values. Avoid passing a key on the command line or committing any config containing credentials. The repository ignores `engine.json`, `engine.local.json`, and `.env` files. If using other config names, exclude them locally.

HTTPS uses normal OS certificate verification. Remote plain HTTP is rejected by default; use `allowInsecureRemoteHttp: true` only on a trusted network when deliberately accepting plaintext transport. Local loopback HTTP works by default. Redirects are not followed. An Engine key is required by the server; a gateway key can be used only if the gateway actually routes these Engine endpoints.

- `skipTlsVerification`: false by default. Set to true only for a trusted development environment with a problematic Engine HTTPS certificate. This disables server certificate validation (including hostname and trust checks), not encryption. A man-in-the-middle can impersonate the server and obtain API keys or other data. Restore normal verification after fixing the certificate. Restart MotionAI StereoKit Demo after editing the config. The app warns in the Engine panel and on startup. The SDK option is `new MotionApiClient(baseUrl, apiKey, skipTlsVerification: true)`; custom handlers must manage TLS themselves. This option does not allow remote plaintext HTTP or enable redirects. Request failures print full exception details to the terminal.
- `generationModel`: ardy (default).
- `recognitionModel`: mg-motionllm-m2t or mg-motionllm-m2dt.
- `language`: auto or an Engine-supported language code. English works without translation; other languages depend on Engine configuration.
- `outputLanguage`: en by default; e.g. ja requires the server's translation service.
- `stream`: true enables SSE progress, not partial motion playback.

The default Engine panel allows model, language, duration, steps, low latency, SSE mode and recognition detail to be adjusted. The URL/key are loaded from config and can be edited/saved in the Engine panel when disconnected and idle. Android supports [JSON import and encrypted storage](ANDROID.md). `--prompt 'Wave the right hand'` pre-fills the prompt. XR input method and font coverage for Japanese depend on StereoKit; CLI prefill can transmit Unicode even if the UI font cannot display it. The UI duration range is 0.5–20 seconds; the SDK accepts 0.2–60 seconds. Use the playback panel to turn looping off, pause, or reset. Cancel aborts the client request; it does not guarantee the upstream GPU inference has stopped. A canceled job cannot replace the current clip. Saving writes the original VRMA bytes, not a recording of the current pose, under `generated/`.

## API

```csharp
using MotionAI.DotNet;
using var client = new MotionApiClient(baseUrl, apiKey);
var health = await client.HealthAsync(ct);
var models = await client.ModelsAsync(ct);
var request = new GenerationRequest("Wave the right hand", Duration: 4, Steps: 4);
byte[] bytes = await client.GenerateStreamAsync(request, p => Console.WriteLine(p), ct);
var clip = MotionClip.Read(bytes);
var description = await client.DescribeAsync(bytes, outputLanguage: "en", ct: ct);
```

`GenerateAsync` is the non-streaming alternative. `DefaultsAsync` exposes Engine defaults for embedding applications. `HealthAsync`, `ModelsAsync`, `DefaultsAsync` return detached JSON objects. `MotionDescription.Raw` retains segment details. `GenerateStreamAsync` validates `final.vrma_base64` and `[DONE]`, with bounded line/event/total size, and reports event types and chunk counts. Progress callbacks may execute on a worker thread. All API methods accept cancellation; the total default request deadline is ten minutes. The SDK caps generation VRMA at 32 MiB and recognition upload at 16 MiB. The API client validates binary signature; `MotionClip.Read` performs full supported-format parsing. Do not call synchronous waits from XR rendering. The demo uses one background job at a time and only touches StereoKit from its frame thread.

| Method | Endpoint |
| --- | --- |
| HealthAsync | GET /health |
| ModelsAsync | GET /v1/models |
| DefaultsAsync | GET /v1/motions/defaults |
| GenerateAsync / GenerateStreamAsync | POST /v1/motions/generations |
| DescribeAsync | POST /v1/motions/descriptions (multipart) |

Shared pose sessions, voice/video and autonomous prefetch are experimental in v0.6.0. See [advanced features](ADVANCED.md). Within-request SSE chunk playback remains future work. TLS opt-out applies to Engine WebSockets as well as REST/SSE.
