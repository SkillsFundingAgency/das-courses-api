using System.Threading;
using System.Threading.Tasks;

namespace SFA.DAS.Courses.Api.AppStart
{
    public interface IKeyVaultSecretClient
    {
        Task<string> GetSecretAsync(string keyVaultIdentifier, string secretName, CancellationToken cancellationToken);
    }
}
