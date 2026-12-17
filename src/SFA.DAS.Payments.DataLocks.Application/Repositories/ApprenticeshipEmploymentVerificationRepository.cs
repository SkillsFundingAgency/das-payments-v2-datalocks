using System;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using SFA.DAS.Payments.Application.Repositories;
using SFA.DAS.Payments.DataLocks.Domain.Services.Apprenticeships;
using SFA.DAS.Payments.DataLocks.Messages.Events;
using SFA.DAS.Payments.Model.Core.Entities;

namespace SFA.DAS.Payments.DataLocks.Application.Repositories
{
    public class ApprenticeshipEmploymentVerificationRepository : IApprenticeshipEmploymentVerificationRepository
    {
        private readonly IPaymentsDataContext dataContext;

        public ApprenticeshipEmploymentVerificationRepository(IPaymentsDataContext dataContext)
        {
            this.dataContext = dataContext;
        }

        public async Task<ApprenticeshipEmploymentVerificationModel> GetByPreEmploymentCorrelationId(Guid correlationId)
        {
            return await dataContext.ApprenticeshipEmploymentVerification
                .FirstOrDefaultAsync(x =>
                    x.PreEmploymentCorrelationId == correlationId)
                .ConfigureAwait(false);
        }

        public async Task Add(ApprenticeshipEmploymentVerificationModel request)
        {
            await dataContext.ApprenticeshipEmploymentVerification.AddAsync(request).ConfigureAwait(false);
            await dataContext.SaveChangesAsync().ConfigureAwait(false);
        }

        public async Task<bool> SetPreEmploymentStatus(Guid correlationId, long apprenticeshipId, EmploymentValidationStatus status)
        {
            var record = await dataContext.ApprenticeshipEmploymentVerification
                .FirstOrDefaultAsync(x =>
                    x.ApprenticeshipId == apprenticeshipId &&
                    x.PreEmploymentCorrelationId == correlationId)
                .ConfigureAwait(false);

            if (record == null)
            {
                return false;
            }

            record.PreEmploymentStatus = (byte)status;
            record.UpdateDate = DateTime.UtcNow;

            await dataContext.SaveChangesAsync().ConfigureAwait(false);

            return true;
        }

        public async Task<ApprenticeshipEmploymentVerificationModel> GetByApprenticeshipId(long apprenticeshipId)
        {
            return await dataContext.ApprenticeshipEmploymentVerification
                .FirstOrDefaultAsync(x => x.ApprenticeshipId == apprenticeshipId)
                .ConfigureAwait(false);
        }

        public async Task<bool> ResetPreEmployment(long apprenticeshipId, Guid correlationId)
        {
            var record = await dataContext.ApprenticeshipEmploymentVerification
                .FirstOrDefaultAsync(x =>
                    x.ApprenticeshipId == apprenticeshipId &&
                    x.PreEmploymentStatus == (byte)EmploymentValidationStatus.NotChecked)
                .ConfigureAwait(false);

            if (record == null)
            {
                return false;
            }

            record.PreEmploymentStatus = (byte)EmploymentValidationStatus.Pending;
            record.PreEmploymentCorrelationId = correlationId;
            record.UpdateDate = DateTime.UtcNow;

            await dataContext.SaveChangesAsync().ConfigureAwait(false);

            return true;
        }

        public async Task<ApprenticeshipEmploymentVerificationModel> GetByInstalmentCorrelationId(Guid correlationId)
        {
            return await dataContext.ApprenticeshipEmploymentVerification
                .FirstOrDefaultAsync(x =>
                    x.FirstHiringGrantCorrelationId == correlationId ||
                    x.SecondHiringGrantCorrelationId == correlationId)
                .ConfigureAwait(false);
        }

        public async Task<bool> ResetInstalment(long apprenticeshipId, Guid correlationId, EmploymentInstalment instalment)
        {
            var record = await dataContext.ApprenticeshipEmploymentVerification
                .FirstOrDefaultAsync(x => x.ApprenticeshipId == apprenticeshipId)
                .ConfigureAwait(false);

            if (record == null || record.GetInstalmentStatus(instalment) != (byte)EmploymentValidationStatus.NotChecked)
            {
                return false;
            }

            record.SetInstalmentStatus(instalment, (byte)EmploymentValidationStatus.Pending);
            record.SetInstalmentCorrelationId(instalment, correlationId);
            record.UpdateDate = DateTime.UtcNow;

            await dataContext.SaveChangesAsync().ConfigureAwait(false);

            return true;
        }

        public async Task<bool> SetInstalmentStatus(Guid correlationId, long apprenticeshipId, EmploymentInstalment instalment, EmploymentValidationStatus status)
        {
            var record = await dataContext.ApprenticeshipEmploymentVerification
                .FirstOrDefaultAsync(x => x.ApprenticeshipId == apprenticeshipId)
                .ConfigureAwait(false);

            if (record == null || record.GetInstalmentCorrelationId(instalment) != correlationId)
            {
                return false;
            }

            record.SetInstalmentStatus(instalment, (byte)status);
            record.UpdateDate = DateTime.UtcNow;

            await dataContext.SaveChangesAsync().ConfigureAwait(false);

            return true;
        }

        public void Dispose()
        {
            (dataContext as PaymentsDataContext)?.Dispose();
        }
    }
}
