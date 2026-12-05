// Local AI (optional, off by default; Ai:Enabled=true): an Ollama container serving one small quantized Qwen model, reached
// through the gateway at /ai/ollama/ (the Ollama REST API: /ai/ollama/api/chat, /ai/ollama/api/generate, ...) and, for
// OpenAI-compatible clients, /ai/ollama/v1/.
//
//   client / module ──► gateway /ai/ollama/** ──(one request at a time, long timeout, streamed)──► ollama ──► model weights volume
//
// Sized for a developer laptop with 4-8 GB of VRAM (or CPU only): one model in memory, one generation at a time.
// The gateway holds a single connection to Ollama, so a second request waits at the gateway until the first one has
// finished streaming, instead of both competing for the GPU. Ollama's own queue (OLLAMA_MAX_QUEUE) is the second
// guard: past it, Ollama answers 503 rather than piling up work.
//
// Run mode only: a published deployment gets its inference servers separately (GPU nodes, sizes and quotas differ).
// Turn it off with Ai:Enabled=false. Ollama (MIT), the Qwen3.5 weights (Apache 2.0) and
// CommunityToolkit.Aspire.Hosting.Ollama (MIT) are all free to use.

using Aspire.Hosting.Yarp;
using Aspire.Hosting.Yarp.Transforms;
using Microsoft.Extensions.Configuration;
using Yarp.ReverseProxy.Configuration;
using Yarp.ReverseProxy.Forwarder;

internal sealed class AiStack
{
    // Ollama 0.40.x serves the Qwen3.5 family (added in 0.17.x). The toolkit's default image tag is older, so pin it.
    private const string OllamaTag = "0.40.19";
    // Qwen3.5 4B at Q4_K_M: about 3.4 GB of weights, fits a 4-8 GB GPU with room for the context, and keeps the
    // family's Arabic and English quality. Ai:Model swaps it (e.g. qwen3.5:9b-q4_K_M on an 8 GB+ GPU, qwen3.5:2b on CPU).
    private const string DefaultModel = "qwen3.5:4b-q4_K_M";
    private const string RoutePrefix = "/ai/ollama";
    // The id Aspire gives the cluster built from the "ollama" resource's endpoint (AddCluster(endpoint) -> cluster_ollama).
    private const string ClusterId = "cluster_ollama";

    private readonly IResourceBuilder<OllamaResource> _ollama;
    private readonly TimeSpan _requestTimeout;

    private AiStack(IResourceBuilder<OllamaResource> ollama, IResourceBuilder<OllamaModelResource> model, TimeSpan requestTimeout)
    {
        _ollama = ollama;
        Model = model;
        _requestTimeout = requestTimeout;
    }

    /// <summary>The model resource: a module that needs it takes WithReference(Model) (ConnectionStrings:qwen).</summary>
    public IResourceBuilder<OllamaModelResource> Model { get; }

    /// <summary>Adds Ollama and its model when Ai:Enabled is true (the default) in run mode; null otherwise.</summary>
    public static AiStack? AddIfEnabled(IDistributedApplicationBuilder builder, Deployment deploy)
    {
        var config = builder.Configuration.GetSection("Ai");
        if (deploy.Publishing || !config.GetValue("Enabled", false)) return null;

        var ollama = builder.AddOllama("ollama")
            .WithImageTag(config["ImageTag"] ?? OllamaTag)
            // The pulled weights (.gguf blobs and manifests under /root/.ollama) survive restarts: the model downloads once.
            .WithDataVolume("hybird-ollama-models")
            // Laptop VRAM: never keep two models resident, never run two generations side by side.
            .WithEnvironment("OLLAMA_MAX_LOADED_MODELS", "1")
            .WithEnvironment("OLLAMA_NUM_PARALLEL", "1")
            // Requests waiting beyond this many get 503 from Ollama (the gateway already lines them up one by one).
            .WithEnvironment("OLLAMA_MAX_QUEUE", config["MaxQueue"] ?? "16")
            // The context window decides most of the KV-cache VRAM; flash attention with a q8_0 KV cache roughly halves it.
            .WithEnvironment("OLLAMA_CONTEXT_LENGTH", config["ContextLength"] ?? "8192")
            .WithEnvironment("OLLAMA_FLASH_ATTENTION", "1")
            .WithEnvironment("OLLAMA_KV_CACHE_TYPE", config["KvCacheType"] ?? "q8_0")
            // How long an idle model stays in VRAM before Ollama unloads it and frees the GPU for other work.
            .WithEnvironment("OLLAMA_KEEP_ALIVE", config["KeepAlive"] ?? "10m");

        // GPU passthrough needs the vendor's container runtime (NVIDIA Container Toolkit, or Docker Desktop with WSL 2
        // on Windows); without it the container does not start, so it is opt-in: Ai:Gpu=nvidia or Ai:Gpu=amd.
        switch ((config["Gpu"] ?? "").Trim().ToLowerInvariant())
        {
            case "": case "none": case "cpu": break;
            case "nvidia": ollama.WithGPUSupport(OllamaGpuVendor.Nvidia); break;
            case "amd": ollama.WithGPUSupport(OllamaGpuVendor.AMD); break;
            case var other: throw new InvalidOperationException($"Ai:Gpu '{other}' is not supported: use nvidia, amd or none.");
        }

        // Pulled on start when missing (the dashboard shows the download); nothing waits for it, so the rest of the
        // lab starts at once.
        var model = ollama.AddModel("qwen", config["Model"] ?? DefaultModel);

        var timeout = TimeSpan.FromMinutes(config.GetValue("RequestTimeoutMinutes", 10));
        return new AiStack(ollama, model, timeout);
    }

    /// <summary>The gateway route and cluster for Ollama (call inside the gateway's WithConfiguration); returns the route.</summary>
    public YarpRoute Route(IYarpConfigurationBuilder yarp)
    {
        var cluster = yarp.AddCluster(_ollama.GetEndpoint("http"))
            // One connection to Ollama: YARP sends one request at a time and the others wait for it, in order.
            // Ready for scale-out: more Ollama nodes become more destinations, each still limited to one.
            .WithHttpClientConfig(new HttpClientConfig
            {
                MaxConnectionsPerServer = 1,
                EnableMultipleHttp2Connections = false,
            })
            // ActivityTimeout is set in Reference below, not here: see the note there.
            .WithForwarderRequestConfig(new ForwarderRequestConfig
            {
                // Stream each NDJSON / server-sent-event chunk to the caller as Ollama writes it.
                AllowResponseBuffering = false,
                Version = new Version(1, 1),
                VersionPolicy = HttpVersionPolicy.RequestVersionOrLower,
            });

        // /ai/ollama/api/chat -> ollama /api/chat (and /ai/ollama/v1/chat/completions -> /v1/chat/completions).
        return yarp.AddRoute($"{RoutePrefix}/{{**catch-all}}", cluster)
            .WithTransformPathRemovePrefix(RoutePrefix);
    }

    /// <summary>
    /// Lets the gateway resolve the Ollama container's address (without waiting for it or its model), and sets the
    /// cluster's long timeout.
    /// </summary>
    public void Reference(IResourceBuilder<YarpResource> gateway) =>
        gateway.WithReference(_ollama.GetEndpoint("http"))
            // A generation can run for minutes; ActivityTimeout restarts on every streamed chunk, so it bounds silence
            // (the wait in line, loading the model, the time to the first token), not the total length. Passed as text:
            // Aspire.Hosting.Yarp 13.6 writes a TimeSpan in ForwarderRequestConfig as its parts (__TOTALSECONDS, ...),
            // which YARP does not read, so the gateway silently kept its 100-second default (checked in the lab: a
            // 130-second request got 504 at 100 s).
            .WithEnvironment($"REVERSEPROXY__CLUSTERS__{ClusterId}__HTTPREQUEST__ACTIVITYTIMEOUT", _requestTimeout.ToString("c"));
}
