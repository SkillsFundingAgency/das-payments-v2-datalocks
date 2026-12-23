using System;
using SFA.DAS.Payments.Model.Core.Entities;

namespace SFA.DAS.Payments.DataLocks.Domain.Services.Apprenticeships
{
    public static class EmploymentInstalmentExtensions
    {
        public static byte GetInstalmentStatus(this ApprenticeshipEmploymentVerificationModel record, EmploymentInstalment instalment)
        {
            switch (instalment)
            {
                case EmploymentInstalment.First:
                    return record.FirstHiringGrantStatus;
                case EmploymentInstalment.Second:
                    return record.SecondHiringGrantStatus;
                default:
                    throw new ArgumentOutOfRangeException(nameof(instalment), instalment, null);
            }
        }

        public static Guid? GetInstalmentCorrelationId(this ApprenticeshipEmploymentVerificationModel record, EmploymentInstalment instalment)
        {
            switch (instalment)
            {
                case EmploymentInstalment.First:
                    return record.FirstHiringGrantCorrelationId;
                case EmploymentInstalment.Second:
                    return record.SecondHiringGrantCorrelationId;
                default:
                    throw new ArgumentOutOfRangeException(nameof(instalment), instalment, null);
            }
        }

        public static void SetInstalmentStatus(this ApprenticeshipEmploymentVerificationModel record, EmploymentInstalment instalment, byte status)
        {
            switch (instalment)
            {
                case EmploymentInstalment.First:
                    record.FirstHiringGrantStatus = status;
                    break;
                case EmploymentInstalment.Second:
                    record.SecondHiringGrantStatus = status;
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(instalment), instalment, null);
            }
        }

        public static void SetInstalmentCorrelationId(this ApprenticeshipEmploymentVerificationModel record, EmploymentInstalment instalment, Guid correlationId)
        {
            switch (instalment)
            {
                case EmploymentInstalment.First:
                    record.FirstHiringGrantCorrelationId = correlationId;
                    break;
                case EmploymentInstalment.Second:
                    record.SecondHiringGrantCorrelationId = correlationId;
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(instalment), instalment, null);
            }
        }
    }
}
