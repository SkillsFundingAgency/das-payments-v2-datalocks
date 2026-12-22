using System;
using System.Collections.Generic;
using System.Linq;
using SFA.DAS.Payments.DataLocks.Domain.Models;
using SFA.DAS.Payments.Model.Core;
using SFA.DAS.Payments.Model.Core.Entities;

namespace SFA.DAS.Payments.DataLocks.Domain.Services.CourseValidation
{
    public interface IGSLApprenticeshipEarningPeriodsValidationProcessor
    {
        (List<EarningPeriod> ValidPeriods, List<EarningPeriod> InValidPeriods)
            ValidatePeriods(
                long ukprn,
                long uln,
                List<EarningPeriod> periods,
                TransactionType transactionType,
                List<ApprenticeshipModel> apprenticeships,
                LearningAim aim,
                int academicYear);
    }

    public class GSLApprenticeshipEarningPeriodsValidationProcessor : IGSLApprenticeshipEarningPeriodsValidationProcessor
    {
        private readonly ApprenticeshipPauseValidator apprenticeshipPauseValidator;

        public GSLApprenticeshipEarningPeriodsValidationProcessor(ApprenticeshipPauseValidator apprenticeshipPauseValidator)
        {
            this.apprenticeshipPauseValidator = apprenticeshipPauseValidator ?? throw new ArgumentNullException(nameof(apprenticeshipPauseValidator));
        }

        public (List<EarningPeriod> ValidPeriods, List<EarningPeriod> InValidPeriods)
            ValidatePeriods(
                long ukprn,
                long uln,
                List<EarningPeriod> periods,
                TransactionType transactionType,
                List<ApprenticeshipModel> apprenticeships,
                LearningAim aim,
                int academicYear)
        {
            var validPeriods = new List<EarningPeriod>();
            var invalidPeriods = new List<EarningPeriod>();

            foreach (var period in periods)
            {
                var apprenticeship = apprenticeships.FirstOrDefault(a =>
                    a.Id == period.ApprenticeshipId &&
                    a.Ukprn == ukprn &&
                    a.Uln == uln);

                if (apprenticeship == null)
                {
                    invalidPeriods.Add(period);
                    continue;
                }

                var validationModel = new DataLockValidationModel
                {
                    EarningPeriod = period,
                    Apprenticeship = apprenticeship,
                    TransactionType = transactionType,
                    Aim = aim,
                    AcademicYear = academicYear
                };

                var validationResult = apprenticeshipPauseValidator.Validate(validationModel);

                if (validationResult.DataLockErrorCode == DataLockErrorCode.DLOCK_12)
                {
                    var failedPeriod = CopyEarningPeriod(period);

                    failedPeriod.DataLockFailures = new List<DataLockFailure>
                    {
                        new DataLockFailure
                        {
                            ApprenticeshipId = apprenticeship.Id,
                            DataLockError = DataLockErrorCode.DLOCK_12
                        }
                    };

                    invalidPeriods.Add(failedPeriod);
                }
                else
                {
                    var validPeriod = CopyEarningPeriod(period);

                    validPeriod.AccountId = apprenticeship.AccountId;
                    validPeriod.ApprenticeshipId = apprenticeship.Id;
                    validPeriod.TransferSenderAccountId = apprenticeship.TransferSendingEmployerAccountId;
                    validPeriod.Priority = apprenticeship.Priority;
                    validPeriod.AgreedOnDate = apprenticeship.AgreedOnDate;
                    validPeriod.ApprenticeshipEmployerType = apprenticeship.ApprenticeshipEmployerType;

                    validPeriods.Add(validPeriod);
                }
            }

            return (validPeriods, invalidPeriods);
        }

        private static EarningPeriod CopyEarningPeriod(EarningPeriod period)
        {
            return new EarningPeriod
            {
                Period = period.Period,
                Amount = period.Amount,
                PriceEpisodeIdentifier = period.PriceEpisodeIdentifier,
                SfaContributionPercentage = period.SfaContributionPercentage,

                AccountId = period.AccountId,
                ApprenticeshipId = period.ApprenticeshipId,
                ApprenticeshipPriceEpisodeId = period.ApprenticeshipPriceEpisodeId,

                TransferSenderAccountId = period.TransferSenderAccountId,

                Priority = period.Priority,
                AgreedOnDate = period.AgreedOnDate,
                ApprenticeshipEmployerType = period.ApprenticeshipEmployerType
            };
        }
    }
}