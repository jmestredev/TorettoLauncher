using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;

namespace TorettoLauncher.Services;

internal enum PlayitClaimCheck
{
    WaitingForUserVisit,
    WaitingForUser,
    UserAccepted,
    UserRejected,
}

internal sealed record PlayitAgentData(
    string AgentId,
    string AgentType,
    string AccountStatus,
    IReadOnlyList<PlayitRemoteTunnel> Tunnels);

internal sealed record PlayitRemoteTunnel(
    string Id,
    string Name,
    string TunnelType,
    string Proto,
    string? LocalIp,
    int LocalPort,
    int PublicPort,
    string? AssignedDomain,
    string? CustomDomain);

internal sealed class PlayitApiClient : IDisposable
{
    private const string BaseAddress = "https://api.playit.gg/";
    private const string AgentType = "self-managed";

    private static readonly JsonSerializerOptions RequestOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
    };

    private static readonly JsonSerializerOptions ResponseOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        PropertyNameCaseInsensitive = true,
    };

    private readonly HttpClient _http;

    public PlayitApiClient()
    {
        _http = new HttpClient
        {
            BaseAddress = new Uri(BaseAddress),
            Timeout = TimeSpan.FromSeconds(45),
        };
        _http.DefaultRequestHeaders.UserAgent.ParseAdd("TorettoLauncher/1.0.2Beta (tunnel integration)");
        _http.DefaultRequestHeaders.Accept.ParseAdd("application/json");
    }

    public async Task<PlayitClaimCheck> CheckClaimAsync(
        string code,
        string version,
        CancellationToken cancellationToken)
    {
        var envelope = await PostAsync(
            "claim/setup",
            new { Code = code, AgentType, Version = version },
            agentKey: null,
            cancellationToken).ConfigureAwait(false);

        if (!IsSuccess(envelope))
        {
            throw new InvalidOperationException(
                "playit.gg no pudo iniciar el vínculo: " + DescribeError(envelope));
        }

        var result = ReadString(envelope);
        return result switch
        {
            "WaitingForUserVisit" => PlayitClaimCheck.WaitingForUserVisit,
            "WaitingForUser" => PlayitClaimCheck.WaitingForUser,
            "UserAccepted" => PlayitClaimCheck.UserAccepted,
            "UserRejected" => PlayitClaimCheck.UserRejected,
            _ => throw new InvalidOperationException(
                "playit.gg devolvió un estado de vínculo desconocido: " + result),
        };
    }

    public async Task<string> ExchangeClaimAsync(
        string code,
        CancellationToken cancellationToken)
    {
        var envelope = await PostAsync(
            "claim/exchange",
            new { Code = code },
            agentKey: null,
            cancellationToken).ConfigureAwait(false);

        if (!IsSuccess(envelope))
        {
            throw new InvalidOperationException(
                "playit.gg no entregó la clave del agente: " + DescribeError(envelope));
        }

        if (envelope.Data.ValueKind != JsonValueKind.Object ||
            !envelope.Data.TryGetProperty("secret_key", out var secretProperty) ||
            secretProperty.ValueKind != JsonValueKind.String ||
            string.IsNullOrWhiteSpace(secretProperty.GetString()))
        {
            throw new InvalidOperationException(
                "playit.gg devolvió una respuesta sin clave de agente.");
        }

        return secretProperty.GetString()!.Trim();
    }

    public async Task<PlayitAgentData> GetAgentDataAsync(
        string agentKey,
        CancellationToken cancellationToken)
    {
        var envelope = await PostAsync(
            "agents/rundata",
            new { },
            agentKey,
            cancellationToken).ConfigureAwait(false);

        if (!IsSuccess(envelope))
        {
            throw new InvalidOperationException(
                "No se pudo consultar el agente de playit.gg: " + DescribeError(envelope));
        }

        if (envelope.Data.ValueKind != JsonValueKind.Object)
        {
            throw new InvalidOperationException(
                "playit.gg devolvió datos de agente inválidos.");
        }

        var agentId = ReadNestedString(envelope.Data, "agent_id");
        if (string.IsNullOrWhiteSpace(agentId))
        {
            throw new InvalidOperationException(
                "playit.gg no identificó al agente vinculado.");
        }

        var tunnels = new List<PlayitRemoteTunnel>();
        if (envelope.Data.TryGetProperty("tunnels", out var tunnelsElement) &&
            tunnelsElement.ValueKind == JsonValueKind.Array)
        {
            foreach (var tunnel in tunnelsElement.EnumerateArray())
            {
                if (tunnel.ValueKind != JsonValueKind.Object)
                {
                    continue;
                }

                tunnels.Add(new PlayitRemoteTunnel(
                    ReadNestedString(tunnel, "id") ?? string.Empty,
                    ReadNestedString(tunnel, "name") ?? string.Empty,
                    ReadNestedString(tunnel, "tunnel_type") ?? string.Empty,
                    ReadNestedString(tunnel, "proto") ?? string.Empty,
                    ReadNestedString(tunnel, "local_ip"),
                    ReadNestedInt(tunnel, "local_port"),
                    ReadNestedPort(tunnel),
                    ReadNestedString(tunnel, "assigned_domain"),
                    ReadNestedString(tunnel, "custom_domain")));
            }
        }

        return new PlayitAgentData(
            agentId,
            ReadNestedString(envelope.Data, "agent_type") ?? string.Empty,
            ReadNestedString(envelope.Data, "account_status") ?? string.Empty,
            tunnels);
    }

    public async Task<bool> CreateMinecraftTunnelAsync(
        string agentKey,
        string agentId,
        string name,
        int localPort,
        CancellationToken cancellationToken)
    {
        var envelope = await PostAsync(
            "tunnels/create",
            new
            {
                Name = name,
                TunnelType = "minecraft-java",
                PortType = "tcp",
                PortCount = 1,
                Origin = new
                {
                    Type = "agent",
                    Data = new
                    {
                        AgentId = agentId,
                        LocalIp = "127.0.0.1",
                        LocalPort = localPort,
                    },
                },
                Enabled = true,
                Alloc = new
                {
                    Type = "region",
                    Details = new
                    {
                        Region = "global",
                    },
                },
            },
            agentKey,
            cancellationToken).ConfigureAwait(false);

        if (!IsSuccess(envelope))
        {
            throw new InvalidOperationException(
                "playit.gg no pudo crear el túnel: " + DescribeError(envelope));
        }

        return true;
    }

    public void Dispose()
    {
        _http.Dispose();
    }

    private async Task<ApiEnvelope> PostAsync(
        string path,
        object body,
        string? agentKey,
        CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, path)
        {
            Content = JsonContent.Create(body, options: RequestOptions),
        };

        if (!string.IsNullOrWhiteSpace(agentKey))
        {
            request.Headers.TryAddWithoutValidation("Authorization", "Agent-Key " + agentKey);
        }

        using var response = await _http.SendAsync(
            request,
            HttpCompletionOption.ResponseHeadersRead,
            cancellationToken).ConfigureAwait(false);

        var content = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        if (string.IsNullOrWhiteSpace(content))
        {
            throw new HttpRequestException(
                $"playit.gg respondió {(int)response.StatusCode} sin datos. Verificá la conexión y el vínculo del agente.");
        }

        ApiEnvelope? envelope;
        try
        {
            envelope = JsonSerializer.Deserialize<ApiEnvelope>(content, ResponseOptions);
        }
        catch (JsonException)
        {
            envelope = null;
        }

        if (envelope is null)
        {
            throw new HttpRequestException(
                $"playit.gg respondió {(int)response.StatusCode} con una respuesta inválida.");
        }

        if (!response.IsSuccessStatusCode && IsSuccess(envelope))
        {
            throw new HttpRequestException(
                $"playit.gg respondió {(int)response.StatusCode}.");
        }

        return envelope;
    }

    private static bool IsSuccess(ApiEnvelope envelope) =>
        string.Equals(envelope.Status, "success", StringComparison.OrdinalIgnoreCase);

    private static string ReadString(ApiEnvelope envelope)
    {
        if (envelope.Data.ValueKind == JsonValueKind.String)
        {
            return envelope.Data.GetString() ?? string.Empty;
        }

        return envelope.Data.ValueKind == JsonValueKind.Undefined
            ? string.Empty
            : envelope.Data.GetRawText();
    }

    private static string? ReadNestedString(JsonElement element, string property)
    {
        if (!element.TryGetProperty(property, out var value) ||
            value.ValueKind != JsonValueKind.String)
        {
            return null;
        }

        return value.GetString();
    }

    private static int ReadNestedInt(JsonElement element, string property)
    {
        if (!element.TryGetProperty(property, out var value))
        {
            return 0;
        }

        if (value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number))
        {
            return number;
        }

        if (value.ValueKind == JsonValueKind.String &&
            int.TryParse(value.GetString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed))
        {
            return parsed;
        }

        return 0;
    }

    private static int ReadNestedPort(JsonElement tunnel)
    {
        if (!tunnel.TryGetProperty("port", out var port) ||
            port.ValueKind != JsonValueKind.Object)
        {
            return 0;
        }

        // The v0 endpoint returns a range; the first value is the allocated public port.
        var from = ReadNestedInt(port, "from");
        return from > 0 ? from : ReadNestedInt(port, "to");
    }

    private static string DescribeError(ApiEnvelope envelope)
    {
        if (envelope.Data.ValueKind == JsonValueKind.String)
        {
            return FriendlyError(envelope.Data.GetString());
        }

        if (envelope.Data.ValueKind == JsonValueKind.Object &&
            envelope.Data.TryGetProperty("message", out var message) &&
            message.ValueKind == JsonValueKind.String)
        {
            return message.GetString() ?? "error desconocido";
        }

        if (envelope.Data.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null)
        {
            return "error desconocido";
        }

        return envelope.Data.GetRawText();
    }

    private static string FriendlyError(string? code)
    {
        if (string.IsNullOrWhiteSpace(code))
        {
            return "error desconocido";
        }

        return code switch
        {
            "InvalidClaimCode" => "el código de vinculación no es válido o ya venció",
            "ClaimCodeExpired" => "el código de vinculación venció",
            "UserRejected" => "el vínculo fue rechazado en el navegador",
            "RequiresVerifiedAccount" => "la cuenta de playit.gg tiene que estar verificada",
            "AgentNotFound" => "no se encontró el agente de playit.gg",
            "AgentVersionTooOld" => "el agente de playit.gg es demasiado antiguo",
            "RequiresPlayitPremium" => "esa función requiere playit.gg Premium",
            "DefaultAgentNotSupported" => "el agente no admite este tipo de túnel",
            "FirewallNotFound" => "no se encontró el firewall indicado",
            "InvalidTunnelName" => "el nombre del túnel no es válido",
            "TunnelNameIsNotAscii" => "el nombre del túnel debe usar solo caracteres ASCII",
            "TunnelNameTooLong" => "el nombre del túnel es demasiado largo",
            "PortAllocNotFound" => "playit.gg no asignó un puerto para el túnel",
            "AllocInvalid" => "la asignación de red de playit.gg no es válida",
            "InvalidOrigin" => "el destino local del túnel no es válido",
            "InvalidAgentId" => "el identificador del agente no es válido",
            "ManagedMissingAgentId" => "falta el agente del túnel",
            "InvalidPortCount" => "la cantidad de puertos del túnel no es válida",
            _ => code,
        };
    }

    private sealed class ApiEnvelope
    {
        [JsonPropertyName("status")]
        public string Status { get; set; } = string.Empty;

        [JsonPropertyName("data")]
        public JsonElement Data { get; set; }
    }
}
