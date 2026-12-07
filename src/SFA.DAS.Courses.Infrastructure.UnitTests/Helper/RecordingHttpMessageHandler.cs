using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace SFA.DAS.Courses.Infrastructure.UnitTests.Helper
{
    /// <summary>Returns the queued responses in order and records each request, including its body.</summary>
    public class RecordingHttpMessageHandler : HttpMessageHandler
    {
        private readonly Queue<Func<HttpResponseMessage>> _responses;

        public RecordingHttpMessageHandler(HttpStatusCode statusCode)
            : this(() => new HttpResponseMessage(statusCode))
        {
        }

        public RecordingHttpMessageHandler(params Func<HttpResponseMessage>[] responses)
        {
            _responses = new Queue<Func<HttpResponseMessage>>(responses);
        }

        public List<RecordedRequest> Requests { get; } = new();

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var body = request.Content == null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
            Requests.Add(new RecordedRequest(request.Method, request.RequestUri, request.Headers.Authorization?.ToString(), request.Content?.Headers.ContentType?.MediaType, body));
            return _responses.Dequeue()();
        }

        public record RecordedRequest(HttpMethod Method, Uri Uri, string Authorization, string ContentType, string Body);
    }
}
