using System;
using System.Threading.Tasks;
using SFA.DAS.Payments.DataLocks.Messages.Events;
using SFA.DAS.Payments.Model.Core.Entities;

namespace SFA.DAS.Payments.DataLocks.Domain.Services.Apprenticeships
{
    public interface IApprenticeshipEmploymentVerificationRepository : IDisposable
    {
        Task<ApprenticeshipEmploymentVerificationModel> GetByPreEmploymentCorrelationId(Guid correlationId);
        Task Add(ApprenticeshipEmploymentVerificationModel request);
        Task<bool> SetPreEmploymentStatus(Guid correlationId, long apprenticeshipId, EmploymentValidationStatus status);
        Task<ApprenticeshipEmploymentVerificationModel> GetByApprenticeshipId(long apprenticeshipId);
        Task<bool> ResetPreEmployment(long apprenticeshipId, Guid correlationId);
        Task<ApprenticeshipEmploymentVerificationModel> GetByInstalmentCorrelationId(Guid correlationId);
        Task<bool> ResetInstalment(long apprenticeshipId, Guid correlationId, EmploymentInstalment instalment);
        Task<bool> SetInstalmentStatus(Guid correlationId, long apprenticeshipId, EmploymentInstalment instalment, EmploymentValidationStatus status);
    }
}