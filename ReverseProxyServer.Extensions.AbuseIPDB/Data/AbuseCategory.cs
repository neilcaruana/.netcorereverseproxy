namespace ReverseProxyServer.Extensions.AbuseIPDB.Data;

/// <summary>
/// AbuseIPDB report categories.
/// See https://www.abuseipdb.com/categories for details.
/// </summary>
public enum AbuseCategory
{
    DnsCompromise = 1,
    DnsPoison = 2,
    FraudOrders = 3,
    DDoSAttack = 4,
    FtpBruteForce = 5,
    PingOfDeath = 6,
    Phishing = 7,
    FraudVoip = 8,
    OpenProxy = 9,
    WebSpam = 10,
    EmailSpam = 11,
    BlogSpam = 12,
    VpnIp = 13,
    PortScan = 14,
    Hacking = 15,
    SqlInjection = 16,
    Spoofing = 17,
    BruteForce = 18,
    BadWebBot = 19,
    ExploitedHost = 20,
    WebAppAttack = 21,
    Ssh = 22,
    IoTTargeted = 23
}
