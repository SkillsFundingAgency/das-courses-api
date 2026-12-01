using System.Collections.Generic;
using System.Threading.Tasks;

namespace SFA.DAS.Courses.Domain.Interfaces
{
    public interface IImportNotificationService
    {
        Task NotifyValidationFailure(List<string> validationMessages, int daysSinceLastSuccessfulImport);
    }
}
