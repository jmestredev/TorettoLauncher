using System;
using System.Collections.Generic;

namespace TorettoLauncher.Models;

public enum PlayitAgentLifecycleState
{
    Unknown,
    Unavailable,
    WaitingForSecret,
    InvalidSecret,
    DisabledOverLimit,
    Starting,
    Running,
    Stopping,
    Error,
}

public sealed record PlayitTunnelInfo(
    string Id,
    string DisplayAddress,
    string Destination,
    bool IsDisabled,
    string? DisabledReason,
    int PublicPort = 0)
{
    public string JoinAddress
    {
        get
        {
            if (string.IsNullOrWhiteSpace(DisplayAddress))
            {
                return string.Empty;
            }

            if (PublicPort <= 0 || HasExplicitPort(DisplayAddress))
            {
                return DisplayAddress;
            }

            return $"{DisplayAddress}:{PublicPort}";
        }
    }

    public bool MatchesPort(int port)
    {
        var separator = Destination.LastIndexOf(':');
        if (separator < 0 || separator == Destination.Length - 1)
        {
            return false;
        }

        return int.TryParse(Destination[(separator + 1)..], out var destinationPort) &&
               destinationPort == port;
    }

    private static bool HasExplicitPort(string address)
    {
        if (address.StartsWith('['))
        {
            var close = address.IndexOf(']');
            return close >= 0 && close + 1 < address.Length && address[close + 1] == ':';
        }

        var firstColon = address.IndexOf(':');
        return firstColon >= 0 && firstColon == address.LastIndexOf(':');
    }
}

public sealed record PlayitAgentSnapshot(
    PlayitAgentLifecycleState State,
    IReadOnlyList<PlayitTunnelInfo> Tunnels,
    string? Message = null,
    string? AccountStatus = null,
    string? LoginUrl = null)
{
    public bool IsRunning => State == PlayitAgentLifecycleState.Running;

    public static PlayitAgentSnapshot Unavailable(string? message = null) =>
        new(PlayitAgentLifecycleState.Unavailable, [], message);
}

public sealed record PlayitProgressUpdate(
    string Message,
    string? ClaimUrl = null);

public sealed record PlayitTunnelRequest(
    string Name,
    int Port);

public sealed record PlayitActivationResult(
    PlayitAgentSnapshot Snapshot,
    int CreatedTunnelCount,
    IReadOnlyList<string> Warnings);
