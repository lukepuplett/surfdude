namespace Evoq.Surfdude.Hypertext.Http
{
    using Evoq.Surfdude.Hypertext;
    using System;
    using System.Net.Http;
    using System.Threading;
    using System.Threading.Tasks;

    internal class SubmitStep : HttpStep
    {
        public SubmitStep(HttpStepContext stepContext, string rel, object sendModel)
            : base(stepContext)
        {
            this.Rel = rel ?? throw new ArgumentNullException(nameof(rel));
            this.SendModel = sendModel ?? throw new ArgumentNullException(nameof(sendModel));
        }

        //

        public string Rel { get; }

        public object SendModel { get; }

        //

        internal override Task<HttpResponseMessage> ExecuteStepRequestAsync(HttpStep previous, CancellationToken cancellationToken)
        {
            var senderControl = previous.Resource.GetControl(this.Rel);
            
            var files = SendFiles.From(this.SendModel);
            var values = new SendDictionary(this.SendModel);
            HttpRequestMessage httpRequest;

            if (files.Count == 0)
            {
                httpRequest = this.StepContext.ResourceFormatter.BuildRequest(values, senderControl);
            }
            else if (this.StepContext.ResourceFormatter is IHypertextFileRequestBuilder fileBuilder)
            {
                httpRequest = fileBuilder.BuildRequest(values, files, senderControl);
            }
            else
            {
                throw new FileInputException(
                    $"Unable to prepare a request for the relation '{this.Rel}'. A file was given, but the media type reader " +
                    $"'{this.StepContext.ResourceFormatter.GetType().Name}' cannot send files.");
            }

            return this.SendReplayableAsync(httpRequest, cancellationToken);
        }
    }
}