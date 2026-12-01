using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace SFA.DAS.Courses.Domain.Interfaces
{
    public interface IReportStore
    {
        /// <summary>Stores the report and returns a URL that recipients can open.</summary>
        Task<Uri> Upload(Stream content, string fileName, CancellationToken cancellationToken = default);
    }
}
