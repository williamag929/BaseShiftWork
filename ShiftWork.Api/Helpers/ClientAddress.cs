using System;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.HttpOverrides;

namespace ShiftWork.Api.Helpers
{
    /// <summary>Where a request comes from, also behind a proxy named in TRUSTED_PROXIES.</summary>
    public static class ClientAddress
    {
        public const string Variable = "TRUSTED_PROXIES";

        public static string? Of(HttpContext http) => http.Connection.RemoteIpAddress is { } ip ? Plain(ip).ToString() : null;

        /// <summary>
        /// An address inside our own network belongs to a proxy or to Docker, so every client shares it and
        /// a limit on it would stop everybody at once.
        /// </summary>
        public static bool IsShared(HttpContext http)
        {
            if (http.Connection.RemoteIpAddress is not { } address) return true;
            var ip = Plain(address);
            if (IPAddress.IsLoopback(ip)) return true;
            if (ip.AddressFamily == AddressFamily.InterNetworkV6) return ip.IsIPv6UniqueLocal || ip.IsIPv6LinkLocal;
            var b = ip.GetAddressBytes();
            return b[0] == 10 || (b[0] == 172 && b[1] is >= 16 and <= 31) || (b[0] == 192 && b[1] == 168);
        }

        private static IPAddress Plain(IPAddress ip) => ip.IsIPv4MappedToIPv6 ? ip.MapToIPv4() : ip;

        /// <summary>Null when no proxy is trusted: then X-Forwarded-For is ignored, because anyone can write it.</summary>
        public static ForwardedHeadersOptions? Options(string? trusted)
        {
            var entries = (trusted ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (entries.Length == 0) return null;
            var options = new ForwardedHeadersOptions { ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto, ForwardLimit = null }; // It stops at the first address that isn't ours. One range may hold several of our proxies.
            options.KnownProxies.Clear();
            options.KnownIPNetworks.Clear();
            foreach (var entry in entries.Where(e => e.Contains('/'))) options.KnownIPNetworks.Add(System.Net.IPNetwork.Parse(entry));
            foreach (var entry in entries.Where(e => !e.Contains('/'))) options.KnownProxies.Add(IPAddress.Parse(entry));
            return options;
        }
    }
}
