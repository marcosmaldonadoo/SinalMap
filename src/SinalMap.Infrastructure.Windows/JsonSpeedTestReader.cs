using System.Text.Json;
using System.Text.Json.Serialization;
using SinalMap.Domain;

namespace SinalMap.Infrastructure.Windows;

public sealed class JsonSpeedTestReader
{
    public async Task<SpeedTestResult?> TryReadAsync(string path, CancellationToken token)
    {
        await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 8192, true);
        using var memory = new MemoryStream();
        var buffer = new byte[8192];
        int count;
        while ((count = await stream.ReadAsync(buffer, token).ConfigureAwait(false)) != 0)
        {
            if (memory.Length + count > JsonSessionReader.MaximumFileBytes) throw new InvalidDataException("O JSON ultrapassa o limite de 4 MiB.");
            memory.Write(buffer, 0, count);
        }
        using var document = JsonDocument.Parse(memory.ToArray(), new JsonDocumentOptions { MaxDepth = 32 });
        if (document.RootElement.ValueKind != JsonValueKind.Object) throw new InvalidDataException("JSON inválido.");
        if (!document.RootElement.TryGetProperty("format", out _)) return null;
        var result = document.RootElement.Deserialize<SpeedTestResult>(Options()) ?? throw new InvalidDataException("Resultado de velocidade vazio.");
        Validate(result);
        return result;
    }

    internal static JsonSerializerOptions Options()
    {
        var options = JsonSessionStore.CreateOptions();
        options.MaxDepth = 32;
        options.RespectNullableAnnotations = true;
        options.RespectRequiredConstructorParameters = true;
        options.Converters.Clear();
        options.Converters.Add(new JsonStringEnumConverter(allowIntegerValues: false));
        return options;
    }

    internal static void Validate(SpeedTestResult result)
    {
        Require(result.Format == SpeedTestResult.FormatName && result.SchemaVersion == 1, "Formato ou versão de velocidade não suportado.");
        Require(result.SessionId != Guid.Empty && result.InterfaceId != Guid.Empty, "Identificadores inválidos.");
        Require(result.Server == SpeedTestResult.ServerOrigin && result.Method == SpeedTestResult.MethodName, "Servidor ou método de velocidade não suportado.");
        Require(Enum.IsDefined(result.Outcome) && result.MonotonicFrequency > 0 && result.CompletedAt.MonotonicTicks >= result.StartedAt.MonotonicTicks,
            "Estado ou relógio inválido.");
        Require(result.LatencyMilliseconds is { Count: <= 5 } && result.Transfers is { Count: <= 200 } &&
            result.Wifi is { Count: > 0 and <= 60 } && result.Issues is { Count: <= 200 }, "Quantidade de observações inválida.");
        Require(result.LatencyMilliseconds.All(x => double.IsFinite(x) && x >= 0), "Latência inválida.");
        Require(result.Transfers.All(t => t is not null && t.Direction is SpeedStage.Download or SpeedStage.Upload && t.Bytes is > 0 and <= 33554432 &&
            double.IsFinite(t.DurationMilliseconds) && t.DurationMilliseconds is > 0 and <= 35000), "Transferência inválida.");
        Require(result.Issues.All(i => i is not null && i.Message is not null && i.Operation is not null), "Ocorrência inválida.");
        Require(result.Transfers.Where(t => t.Direction == SpeedStage.Download).Sum(t => t.Bytes) <= 128L * 1024 * 1024 &&
            result.Transfers.Where(t => t.Direction == SpeedStage.Upload).Sum(t => t.Bytes) <= 64L * 1024 * 1024, "Limite de tráfego excedido.");
        var previous = TimeSpan.Zero;
        foreach (var observation in result.Wifi)
        {
            Require(observation is not null && observation.Offset >= previous && observation.Offset <= TimeSpan.FromMinutes(3) &&
                observation.Snapshot is not null, "Observação Wi-Fi inválida.");
            previous = observation.Offset;
        }
    }

    private static void Require([System.Diagnostics.CodeAnalysis.DoesNotReturnIf(false)] bool condition, string message)
    { if (!condition) throw new InvalidDataException(message); }
}
