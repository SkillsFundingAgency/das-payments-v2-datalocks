using System;
using SFA.DAS.Payments.Model.Core.Entities;

namespace SFA.DAS.Payments.DataLocks.Domain.Services.Apprenticeships
{
    public static class EmploymentInstalmentExtensions
    {
        public static byte GetInstalmentStatus(this ApprenticeshipEmploymentVerificationModel record, EmploymentInstalment instalment)
        {
            return instalment switch
            {
                EmploymentInstalment.First => record.FirstHiringGrantStatus,
                EmploymentInstalment.Second => record.SecondHiringGrantStatus,
                _ => throw new ArgumentOutOfRangeException(nameof(instalment), instalment, null)
            };
        }

        public static Guid? GetInstalmentCorrelationId(this ApprenticeshipEmploymentVerificationModel record, EmploymentInstalment instalment)
        {
            return instalment switch
            {
                EmploymentInstalment.First => record.FirstHiringGrantCorrelationId,
                EmploymentInstalment.Second => record.SecondHiringGrantCorrelationId,
                _ => throw new ArgumentOutOfRangeException(nameof(instalment), instalment, null)
            };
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
