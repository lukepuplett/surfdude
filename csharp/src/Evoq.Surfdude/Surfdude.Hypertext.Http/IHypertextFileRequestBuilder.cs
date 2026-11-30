namespace Evoq.Surfdude.Hypertext.Http
{
    using System.Collections.Generic;
    using System.Net.Http;

    /// <summary>
    /// Implemented by a formatter that can send files. It is separate from <see cref="IHypertextResourceFormatter"/>
    /// so that a formatter written before files existed keeps compiling; a formatter without it refuses a file
    /// with a clear message instead of sending something wrong.
    /// </summary>
    public interface IHypertextFileRequestBuilder
    {
        /// <summary>
        /// Builds the one request for a control from text values and files. The files are checked against
        /// the control's inputs, and nothing is sent if one does not fit.
        /// </summary>
        HttpRequestMessage BuildRequest(IDictionary<string, string> sendPairs, IDictionary<string, SendFile> files, IHypertextControl hypertextControl);
    }
}
