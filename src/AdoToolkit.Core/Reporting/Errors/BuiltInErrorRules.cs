using AdoToolkit.Core.Configuration;

namespace AdoToolkit.Core.Reporting.Errors;

// The generic errors every report knows: failures of the environment that say nothing about the
// test. The list is short on purpose: a rule that is too wide would set a real regression apart.
// Each text was read from the local runtime or a downloaded package, as its comment says; a form
// that could not be read stays out (V-41, V-42), and a configured rule can add it.
internal static class BuiltInErrorRules
{
    internal static IReadOnlyList<ErrorRule> All { get; } =
    [
        // Selenium.WebDriver 4.50.0: the W3C error names, the HTTP timeout of a command, the driver
        // service that does not start or stops, and a request to the driver that failed, whose text
        // goes on with the cause, such as a refused connection: the driver comes first, since the
        // application may be up. "chrome not reachable" and "disconnected" are chromedriver's (V-42).
        new("WebDriverSession", ["session not created*", "invalid session id*", "no such window*", "*chrome not reachable*",
            "*disconnected: not connected to DevTools*", "*The HTTP request to the remote WebDriver server for URL * timed out after * seconds*",
            "*Timed out waiting for driver service to initialize after*",
            "*An unknown exception was encountered sending an HTTP request to the remote WebDriver server for URL*",
            "*Driver service process exited unexpectedly before initialization completed*"], true, "WebDriverSession"),
        // SQL Server that cannot be reached: Microsoft.Data.SqlClient 7.1.2 and System.Data of .NET
        // Framework 4.8 (Snix_Connect, SQL_Timeout_*, ADP_PooledOpenTimeout and Snix_*, whose SSPI text
        // .NET Framework writes "occured"), and the fr resources of SqlClient 7.1.2. Before the network
        // rules: its text names the socket error that caused it. A query that runs too long, "Execution
        // Timeout Expired", is left out: a slow query of the product causes it too.
        new("DatabaseUnavailable", ["*A network-related or instance-specific error occurred while establishing a connection to SQL Server*",
            "*Connection Timeout Expired.*", "*Timeout expired. The timeout period elapsed prior to obtaining a connection from the pool*",
            "*A transport-level error has occurred*", "*A transport-level error has occured*",
            "*Une erreur liée au réseau ou spécifique à l'instance s'est produite lors de l'établissement d'une connexion à SQL Server*",
            "*Le délai d'attente pour la connexion expiré.*", "*Le délai d'attente s'est écoulé avant obtention d'une connexion du pool*",
            "*Une erreur de niveau transport s'est produite*"], true, "DatabaseUnavailable"),
        // TLS: System.Net.Http of .NET 10 (net_http_ssl_connection_failed), System.dll of .NET Framework
        // 4.8 (net_webstatus_TrustFailure, net_webstatus_SecureChannelFailure), Chromium's net errors.
        // Before ConnectionReset, since .NET Framework writes it after "The underlying connection was closed:".
        new("TlsFailure", ["*The SSL connection could not be established*", "*Could not establish trust relationship for the SSL/TLS secure channel*",
            "*Could not create SSL/TLS secure channel*", "*net::ERR_SSL_PROTOCOL_ERROR*", "*net::ERR_CERT_*"], true, "TlsFailure"),
        // A connection or a request that ran out of time: Winsock 10060 in English; System.Net.Http of
        // .NET 10 (net_http_request_timedout); Chromium's net errors. The French Winsock texts are V-46.
        new("NetworkTimeout", ["*A connection attempt failed because the connected party did not properly respond after a period of time*",
            "*The request was canceled due to the configured HttpClient.Timeout of * seconds elapsing*", "*net::ERR_CONNECTION_TIMED_OUT*",
            "*net::ERR_TIMED_OUT*"], true, "NetworkTimeout"),
        // System.dll of .NET Framework 4.8 (net_webstatus_Timeout, net_timeout), on a line that names
        // WebException: alone, it is the default text of any TimeoutException.
        new("NetworkTimeout", ["*The operation has timed out*"], true, "NetworkTimeout", ["WebException"]),
        // A connection that the other side closed: Winsock 10054 and 10053 in English; System.dll of
        // .NET Framework 4.8 (net_connclosed); System.Net.Http of .NET 10
        // (net_http_invalid_response_premature_eof); Chromium's net errors. French Winsock: V-46.
        new("ConnectionReset", ["*An existing connection was forcibly closed by the remote host*",
            "*An established connection was aborted by the software in your host machine*", "*The underlying connection was closed*",
            "*The response ended prematurely*", "*net::ERR_CONNECTION_RESET*", "*net::ERR_CONNECTION_CLOSED*", "*net::ERR_EMPTY_RESPONSE*"],
            true, "ConnectionReset"),
        // Winsock 10061 in English, as .NET 10 and .NET Framework 4.8 show it; Chrome's net error; the
        // .NET Framework WebException status ConnectFailure (System.dll, net_webstatus_ConnectFailure).
        new("ConnectionRefused", ["*No connection could be made because the target machine actively refused it*",
            "*net::ERR_CONNECTION_REFUSED*", "*Unable to connect to the remote server*"], true, "ConnectionRefused"),
        // Winsock 11001 in English; .NET Framework net_webstatus_NameResolutionFailure; Chrome's net error.
        new("NameResolution", ["*No such host is known*", "*The remote name could not be resolved*", "*net::ERR_NAME_NOT_RESOLVED*"],
            true, "NameResolution"),
        // The status shapes of System.Net.Http net_http_message_not_success_statuscode_reason ("{0} ({1})")
        // and of System.dll net_servererror with WebException's "({0}) {1}": neither depends on the
        // language, only the line must name the HTTP exception or hold its English text.
        new("ServerUnavailable", ["*: 502 (*", "*: 503 (*", "*: 504 (*", "*(502)*", "*(503)*", "*(504)*"], true, "ServerUnavailable",
            ["HttpRequestException", "WebException", "Response status code does not indicate success", "The remote server returned an error"]),
        // chromedriver's page load timeout (V-42).
        new("PageLoadTimeout", ["timeout: Timed out receiving message from renderer*"], true, "PageLoadTimeout"),
        // Playwright's action timeout, the driver's "Timeout {0}ms exceeded." in Microsoft.Playwright
        // 1.41.2 and 1.63.0, which the environment causes more often than the test. A wait for an
        // event, "… exceeded while waiting for event …", stays specific: a download or a popup that
        // never comes says something about the test.
        new("PlaywrightTimeout", ["Timeout *ms exceeded."], true, "PlaywrightTimeout"),
    ];

    // The rules of one report: the configured ones in file order, compiled for that report, then the
    // built-in ones. The first rule that matches wins.
    internal static IReadOnlyList<ErrorRule> AfterConfigured(IReadOnlyList<ErrorRuleOptions> configured)
    {
        ArgumentNullException.ThrowIfNull(configured);
        return [.. configured.Select(static rule => new ErrorRule(rule.Name, rule.Patterns, rule.Generic)), .. All];
    }
}
