using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Security;
using System.Security.Cryptography.X509Certificates;

namespace WebOne
{
	/// <summary>
	/// HTTP download/upload operation client
	/// </summary>
	class HttpOperation
	{
		private LogWriter Log;

		/// <summary>
		/// Uniform Resource Locator of content which should be accessed on the HTTP operation
		/// </summary>
		internal Uri URL { get; set; }
		/// <summary>
		/// HTTP Method, used on this operation
		/// </summary>
		internal string Method { get; set; }

		/// <summary>
		/// Use HTTPS protocol for this operation
		/// </summary>
		internal bool SecureConnection { get; set; }

		/// <summary>
		/// Full HTTP client request
		/// </summary>
		internal HttpRequestMessage Request { get; set; }
		/// <summary>
		/// HTTP request headers
		/// </summary>
		internal WebHeaderCollection RequestHeaders { get; set; }
		/// <summary>
		/// HTTP request body (if any)
		/// </summary>
		internal Stream RequestStream { get; set; }
		/// <summary>
		/// HTTP version, used on this operation
		/// </summary>
		internal string HttpVersion { get; set; }

		/// <summary>
		/// Full HTTP server response
		/// </summary>
		internal HttpResponseMessage Response { get; private set; }
		/// <summary>
		/// HTTP response headers
		/// </summary>
		internal WebHeaderCollection ResponseHeaders { get; private set; }
		/// <summary>
		/// HTTP response body (if any)
		/// </summary>
		internal Stream ResponseStream { get; private set; }


		/// <summary>
		/// Create HTTP operation client instance
		/// </summary>
		/// <param name="Log">Log writer for this operation</param>
		internal HttpOperation(LogWriter Log)
		{
			this.Log = Log;
			this.SecureConnection = false;
		}

		/// <summary>
		/// Perform a HTTP request (content retreive or upload) on this operation
		/// </summary>
		internal void SendRequest()
		{
			Request = new HttpRequestMessage();
			Request.RequestUri = URL;
			Request.Method = new HttpMethod(Method);

			if (string.IsNullOrWhiteSpace(HttpVersion)) HttpVersion = ConfigFile.RemoteHttpVersion;

			if (HttpVersion == "auto")
			{
				if (Environment.OSVersion.Platform == PlatformID.Win32NT && Environment.OSVersion.Version.Major < 10)
				{
					Request.VersionPolicy = HttpVersionPolicy.RequestVersionOrLower;
					Request.Version = new Version(1, 1);
					//HTTP/2 in .NET 6 works only on Linux, macOS and Windows 10+ (partial support on Win8+ too)
				}
				else
				{
					Request.VersionPolicy = HttpVersionPolicy.RequestVersionOrLower;
					Request.Version = new Version(2, 0);
					//Why not HTTP/3? Its support is limited in .NET 6: https://devblogs.microsoft.com/dotnet/http-3-support-in-dotnet-6/
				}
			}
			else
			{
				switch (HttpVersion.Length)
				{
					case 4:
						Request.Version = new Version(HttpVersion[1..]);
						break;
					case 5:
						Request.Version = new Version(HttpVersion[2..]);
						break;
				}

				switch (HttpVersion[0])
				{
					case '=':
						Request.VersionPolicy = HttpVersionPolicy.RequestVersionExact;
						break;
					case '>':
						Request.VersionPolicy = HttpVersionPolicy.RequestVersionOrHigher;
						break;
					case '<':
						Request.VersionPolicy = HttpVersionPolicy.RequestVersionOrLower;
						break;
					default:
						throw new ArgumentException("Bad remote HTTP version specified");
				}
			}

			// Per RFC 9110 s7.6.1 and RFC 9113 s8.2.2, hop-by-hop headers (including any
			// headers named in Connection) must not be forwarded upstream; HTTP/2 servers
			// reject them with PROTOCOL_ERROR (0x1).
			HashSet<string> hopByHopHeaders = null;
			string connectionHeader = RequestHeaders["Connection"];
			if (!string.IsNullOrWhiteSpace(connectionHeader))
			{
				hopByHopHeaders = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
				foreach (string token in connectionHeader.Split(','))
				{
					string name = token.Trim();
					if (name.Length > 0) hopByHopHeaders.Add(name);
				}
			}

			foreach (var rqhdr in RequestHeaders.AllKeys)
			{
				if (rqhdr.EndsWith("-Encoding", StringComparison.OrdinalIgnoreCase) && RequestHeaders[rqhdr].Contains("xpress") && ConfigFile.AllowHttpCompression)
				{ Log.WriteLine(" Warning: This connection to server may use unsupported 'xpress' compression algorithm. Consider set AllowHttpCompression=false to get out some possible errors."); }

				if (rqhdr.StartsWith("Proxy-", StringComparison.OrdinalIgnoreCase) ||
					rqhdr.EndsWith("-Encoding", StringComparison.OrdinalIgnoreCase) ||
					rqhdr.Equals("Host", StringComparison.OrdinalIgnoreCase) ||
					rqhdr.Equals("Connection", StringComparison.OrdinalIgnoreCase) ||
					rqhdr.Equals("Keep-Alive", StringComparison.OrdinalIgnoreCase) ||
					rqhdr.Equals("Upgrade", StringComparison.OrdinalIgnoreCase) ||
					(rqhdr.Equals("TE", StringComparison.OrdinalIgnoreCase) && !string.Equals(RequestHeaders[rqhdr]?.Trim(), "trailers", StringComparison.OrdinalIgnoreCase)) ||
					(hopByHopHeaders != null && hopByHopHeaders.Contains(rqhdr)))
				{
					continue;
				}
				Request.Headers.TryAddWithoutValidation(rqhdr, RequestHeaders[rqhdr]);
			}
			if (RequestStream != null)
			{
				Request.Content = new StreamContent(RequestStream);
				if (RequestHeaders["Content-Length"] != null) Request.Content.Headers.TryAddWithoutValidation("Content-Length", RequestHeaders["Content-Length"]);
				if (RequestHeaders["Content-Type"] != null) Request.Content.Headers.TryAddWithoutValidation("Content-Type", RequestHeaders["Content-Type"]);
				if (RequestHeaders["Content-Disposition"] != null) Request.Content.Headers.TryAddWithoutValidation("Content-Disposition", RequestHeaders["Content-Disposition"]);
				if (RequestHeaders["Content-Location"] != null) Request.Content.Headers.TryAddWithoutValidation("Content-Location", RequestHeaders["Content-Location"]);
				if (RequestHeaders["Content-Range"] != null) Request.Content.Headers.TryAddWithoutValidation("Content-Range", RequestHeaders["Content-Range"]);
			}

			foreach (string SslHost in ConfigFile.ForceHttps)
			{
				if (Request.RequestUri.Host.StartsWith(SslHost) || SecureConnection)
				{
					UriBuilder ub = new(Request.RequestUri);
					ub.Scheme = "https";
					if (ub.Port == 80) ub.Port = 443;
					Request.RequestUri = ub.Uri;
					URL = ub.Uri;
#if DEBUG
					Log.WriteLine(" Willfully secure request.");
#endif
					break;
				}
			}

			try
			{
				var resp = Program.HTTPClient.SendAsync(Request, HttpCompletionOption.ResponseHeadersRead);
				resp.Wait();
				Response = resp.Result;
				//Response = Program.HTTPClient.Send(Request);
			}
			catch (AggregateException ex)
			{
				throw ex.InnerException;
			}
			ResponseHeaders = null;
			ResponseStream = null;
		}

		/// <summary>
		/// Retreive server response on HTTP request of this operation
		/// </summary>
		internal void GetResponse()
		{
			if (Response == null) throw new InvalidOperationException("HTTP request must be sent and be successful first.");

			ResponseHeaders = new WebHeaderCollection();
			foreach (var rshdr in Response.Headers)
			{
				foreach (var rshdrval in rshdr.Value)
				{
					ResponseHeaders.Add(rshdr.Key, rshdrval);
				}
			}

			foreach (var rshdr in Response.Content.Headers)
			{
				foreach (var rshdrval in rshdr.Value)
				{
					ResponseHeaders.Add(rshdr.Key, rshdrval);
				}
			}

			foreach (var rshdr in Response.TrailingHeaders)
			{
				foreach (var rshdrval in rshdr.Value)
				{
					ResponseHeaders.Add(rshdr.Key, rshdrval);
				}
			}

			ResponseStream = Response.Content.ReadAsStream();
		}
	}

	/// <summary>
	/// An TLS/SSL error representation
	/// </summary>
	internal class TlsPolicyErrorException : Exception
	{
		public new string Message;
		public SslStream ProblematicStream;
		public X509Certificate Certificate;
		public X509Chain Chain;
		public SslPolicyErrors PolicyError;

		public TlsPolicyErrorException(SslStream ProblematicStream, X509Certificate Certificate, X509Chain Chain, SslPolicyErrors PolicyError)
		{
			this.ProblematicStream = ProblematicStream;
			this.Certificate = Certificate;
			this.Chain = Chain;
			this.PolicyError = PolicyError;
			this.Message = "TLS Policy Error(s): " + PolicyError.ToString();
		}
	}
}
