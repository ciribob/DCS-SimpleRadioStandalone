using System;
using System.Net;

namespace AutoUpdater;

// WebClient is obsolete, but it works, and an updater that can't update is the last thing to break
#pragma warning disable SYSLIB0014
public class MyWebClient : WebClient
#pragma warning restore SYSLIB0014
{
    protected override WebRequest GetWebRequest(Uri address)
    {
        var wr = base.GetWebRequest(address);
        wr.Timeout = 5000; // timeout in milliseconds (ms)
        return wr;
    }
}