using System;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using SFA.DAS.Courses.Infrastructure.Exceptions;

namespace SFA.DAS.Courses.Infrastructure.Api
{
    public class TeamsWebhookClient : ITeamsWebhookClient
    {
        private readonly HttpClient _httpClient;

        public TeamsWebhookClient(HttpClient httpClient)
        {
            _httpClient = httpClient;
        }

        public async Task Post(string webhookUrl, object payload, CancellationToken cancellationToken = default)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(webhookUrl);
            ArgumentNullException.ThrowIfNull(payload);

            using var content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json");
            using var response = await _httpClient.PostAsync(webhookUrl, content, cancellationToken);

            if (!response.IsSuccessStatusCode)
            {
                // the webhook URL contains a secret so it is deliberately left out of the message
                var responseBody = await response.Content.ReadAsStringAsync(cancellationToken);
                if (responseBody.Length > 2000)
                {
                    responseBody = responseBody[..2000];
                }

                throw new ImportNotificationException(
                    $"Teams webhook returned {(int)response.StatusCode} {response.ReasonPhrase}. Response: {responseBody}",
                    responseBody: responseBody);
            }
        }
    }
}
