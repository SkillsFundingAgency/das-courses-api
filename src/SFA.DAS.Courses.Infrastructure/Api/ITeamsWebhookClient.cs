using System.Threading;
using System.Threading.Tasks;

namespace SFA.DAS.Courses.Infrastructure.Api
{
    public interface ITeamsWebhookClient
    {
        Task Post(string webhookUrl, object payload, CancellationToken cancellationToken = default);
    }
}
