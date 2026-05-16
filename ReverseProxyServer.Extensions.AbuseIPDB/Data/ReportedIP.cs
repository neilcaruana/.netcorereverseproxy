using System.Text.Json.Serialization;

namespace ReverseProxyServer.Extensions.AbuseIPDB.Data
{
    /// <summary>
    /// A result of an IP report request.
    /// </summary>
    public class ReportedIP
    {
        /// <summary>
        /// The IP address that was reported.
        /// </summary>
        [JsonPropertyName("ipAddress")]
        public string? IPAddress { get; set; }

        /// <summary>
        /// The updated abuse confidence score after the report.
        /// </summary>
        [JsonPropertyName("abuseConfidenceScore")]
        public int AbuseConfidenceScore { get; set; }
    }

    /// <summary>
    /// A container for <see cref="ReportedIP"></see>.
    /// </summary>
    public class ReportedIPContainer
    {
        [JsonPropertyName("data")]
        public ReportedIP? Data { get; set; }
    }
}
