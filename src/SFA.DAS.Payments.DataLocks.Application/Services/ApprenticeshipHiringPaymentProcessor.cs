using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using UUIDNext;
using SFA.DAS.CommitmentsV2.Messages.Events;
using SFA.DAS.EmploymentVerificationService.Messages.Learner.Commands;
using SFA.DAS.EmploymentVerificationService.Messages.Learner.Events;
using SFA.DAS.Payments.Application.Infrastructure.Logging;
using SFA.DAS.Payments.DataLocks.Application.Infrastructure.Messaging;
using SFA.DAS.Payments.DataLocks.Domain.Services.Apprenticeships;
using SFA.DAS.Payments.Model.Core;
using SFA.DAS.Payments.Model.Core.Entities;
using SFA.DAS.Payments.Model.Core.Incentives;

namespace SFA.DAS.Payments.DataLocks.Application.Services
{
    //Looking at the other processors the interface style is done like this, not sure if we need to fix that int he future
    public interface IApprenticeshipHiringPaymentProcessor
    {
        Task Process(ApprenticeshipCreatedEvent createdEvent);
        Task ProcessCompleted(VerifyNotEmployedCompleted completedMessage);
        Task<List<IncentiveEarning>> FilterIneligibleFirstHiringPaymentEarnings(List<IncentiveEarning> incentiveEarnings);
        Task RequestPreEmploymentCheckFromEarning(long apprenticeshipId, long uln, long accountId, DateTime learningStartDate, ApprenticeshipEmployerType employerType, int? ageAtStartOfLearning);
    }

    public class ApprenticeshipHiringPaymentProcessor : IApprenticeshipHiringPaymentProcessor
    {
        private readonly IPaymentLogger logger;
        private readonly IEmploymentVerificationMessageSender employmentVerificationMessageSender;
        private readonly IApprenticeshipEmploymentVerificationService employmentVerificationService;

        private const int LearnerAgeThreshold = 25;
        private const int MaximumPreEmploymentDays = 150;
        private const int PreEmploymentCheckDurationDays = 60;

        private static readonly DateTime EarliestEligibleLearningStartDate = new DateTime(2026, 10, 1);
        private static readonly DateTime SpecialCaseEmploymentCheckStartDate = new DateTime(2026, 5, 1);

        public ApprenticeshipHiringPaymentProcessor(
            IPaymentLogger logger,
            IEmploymentVerificationMessageSender employmentVerificationMessageSender,
            IApprenticeshipEmploymentVerificationService employmentVerificationService)
        {
            this.logger = logger ?? throw new ArgumentNullException(nameof(logger));
            this.employmentVerificationMessageSender = employmentVerificationMessageSender
                ?? throw new ArgumentNullException(nameof(employmentVerificationMessageSender));
            this.employmentVerificationService = employmentVerificationService
                ?? throw new ArgumentNullException(nameof(employmentVerificationService));
        }

        public async Task Process(ApprenticeshipCreatedEvent createdEvent)
        {
            try
            {
                if (createdEvent == null)
                {
                    throw new ArgumentNullException(nameof(createdEvent));
                }

                logger.LogDebug($"Now checking apprenticeship hiring payment eligibility for Apprenticeship id: {createdEvent.ApprenticeshipId}.");

                if (createdEvent.ApprenticeshipEmployerTypeOnApproval == CommitmentsV2.Types.ApprenticeshipEmployerType.Levy)
                {
                    logger.LogInfo($"Hiring payment not applicable for apprenticeship {createdEvent.ApprenticeshipId} because the employer is a levy payer.");
                    return;
                }

                var learningStartDate = createdEvent.StartDate;
                var learnerDateOfBirth = createdEvent.DateOfBirth;

                if (learningStartDate == default || learnerDateOfBirth == default)
                {
                    logger.LogInfo($"Hiring payment skipped for apprenticeship {createdEvent.ApprenticeshipId} because the learning start date or date of birth was not supplied.");
                    return;
                }

                if (learningStartDate.Date < EarliestEligibleLearningStartDate)
                {
                    logger.LogInfo($"Hiring payment not eligible for apprenticeship {createdEvent.ApprenticeshipId} because the learning start date is before 01/10/2026.");
                    return;
                }

                var ageAtStartDate = learnerDateOfBirth.GetAgeAt(learningStartDate);
                if (ageAtStartDate >= LearnerAgeThreshold)
                {
                    logger.LogInfo($"Hiring payment not eligible for apprenticeship {createdEvent.ApprenticeshipId} because the learner is age {ageAtStartDate} at learning start date.");
                    return;
                }

                var employmentStartDate = CalculateEmploymentStartDate(learningStartDate);

                var correlationId = Uuid.NewDatabaseFriendly(Database.SqlServer);
                var apprenticeshipId = createdEvent.ApprenticeshipId;

                await employmentVerificationService
                    .Save(BuildPendingVerification(apprenticeshipId, correlationId))
                    .ConfigureAwait(false);

                await PublishVerifyNotEmployed(
                    correlationId,
                    apprenticeshipId,
                    long.Parse(createdEvent.Uln),
                    createdEvent.AccountId,
                    employmentStartDate).ConfigureAwait(false);

                logger.LogInfo($"Published VerifyNotEmployed message for apprenticeship {createdEvent.ApprenticeshipId}. Employment check start date: {employmentStartDate:yyyy-MM-dd}.");
            }
            catch (Exception ex)
            {
                logger.LogError($"Error processing the apprenticeship hiring payment eligibility check. Error: {ex.Message}", ex);
                throw;
            }
        }

        public async Task RequestPreEmploymentCheckFromEarning(long apprenticeshipId, long uln, long accountId, DateTime learningStartDate, ApprenticeshipEmployerType employerType, int? ageAtStartOfLearning)
        {
            try
            {
                if (employerType == ApprenticeshipEmployerType.Levy)
                {
                    logger.LogInfo($"Pre-employment check not requested for apprenticeship {apprenticeshipId} from earnings because the employer is a levy payer.");
                    return;
                }

                if (learningStartDate.Date < EarliestEligibleLearningStartDate)
                {
                    logger.LogInfo($"Pre-employment check not requested for apprenticeship {apprenticeshipId} from earnings because the learning start date is before 01/10/2026.");
                    return;
                }

                if (ageAtStartOfLearning is not < LearnerAgeThreshold)
                {
                    logger.LogInfo($"Pre-employment check not requested for apprenticeship {apprenticeshipId} from earnings because the learner age at learning start ({ageAtStartOfLearning?.ToString() ?? "not supplied"}) is not eligible.");
                    return;
                }

                var existing = await employmentVerificationService
                    .GetByApprenticeshipId(apprenticeshipId)
                    .ConfigureAwait(false);

                var correlationId = Uuid.NewDatabaseFriendly(Database.SqlServer);

                if (existing == null)
                {
                    await employmentVerificationService
                        .Save(BuildPendingVerification(apprenticeshipId, correlationId))
                        .ConfigureAwait(false);
                }
                else if (existing.PreEmploymentStatus == (byte)EmploymentValidationStatus.NotChecked)
                {
                    var reset = await employmentVerificationService
                        .ResetPreEmployment(apprenticeshipId, correlationId)
                        .ConfigureAwait(false);

                    if (!reset)
                    {
                        logger.LogWarning($"Unable to reset the pre-employment check for apprenticeship {apprenticeshipId}. No request was published.");
                        return;
                    }
                }
                else
                {
                    logger.LogDebug($"Pre-employment check already requested for apprenticeship {apprenticeshipId}. Status: {(EmploymentValidationStatus)existing.PreEmploymentStatus}.");
                    return;
                }

                var employmentStartDate = CalculateEmploymentStartDate(learningStartDate);

                await PublishVerifyNotEmployed(correlationId, apprenticeshipId, uln, accountId, employmentStartDate)
                    .ConfigureAwait(false);

                logger.LogInfo($"Published VerifyNotEmployed message for apprenticeship {apprenticeshipId} from earnings. Employment check start date: {employmentStartDate:yyyy-MM-dd}.");
            }
            catch (Exception ex)
            {
                logger.LogError($"Error requesting the pre-employment check for apprenticeship {apprenticeshipId} from earnings. Error: {ex.Message}", ex);
                throw;
            }
        }

        private static DateTime CalculateEmploymentStartDate(DateTime learningStartDate)
        {
            return learningStartDate.Date == EarliestEligibleLearningStartDate
                ? SpecialCaseEmploymentCheckStartDate
                : learningStartDate.Date.AddDays(-MaximumPreEmploymentDays);
        }

        private static ApprenticeshipEmploymentVerificationModel BuildPendingVerification(long apprenticeshipId, Guid correlationId)
        {
            return new ApprenticeshipEmploymentVerificationModel
            {
                ApprenticeshipId = apprenticeshipId,
                PreEmploymentStatus = (byte)EmploymentValidationStatus.Pending,
                PreEmploymentCorrelationId = correlationId,
                FirstHiringGrantStatus = (byte)EmploymentValidationStatus.NotChecked,
                FirstHiringGrantCorrelationId = correlationId,
                SecondHiringGrantStatus = (byte)EmploymentValidationStatus.NotChecked,
                SecondHiringGrantCorrelationId = correlationId,
                CreationDate = DateTime.UtcNow,
                UpdateDate = DateTime.UtcNow
            };
        }

        private Task PublishVerifyNotEmployed(Guid correlationId, long apprenticeshipId, long uln, long accountId, DateTime employmentStartDate)
        {
            var message = new VerifyNotEmployed
            {
                CorrelationId = correlationId,
                ApprenticeshipId = apprenticeshipId,
                ULN = uln,
                EmployerAccountIdentifier = accountId,
                StartDate = employmentStartDate,
                Reference = $"Apprenticeship Hiring Payment Eligibility Check - ApprenticeshipId:{apprenticeshipId}",
                DurationInDays = PreEmploymentCheckDurationDays
            };

            return employmentVerificationMessageSender.Publish(message);
        }

        public async Task ProcessCompleted(VerifyNotEmployedCompleted completedMessage)
        {
            try
            {
                if (completedMessage == null)
                {
                    throw new ArgumentNullException(nameof(completedMessage));
                }

                logger.LogDebug($"Processing VerifyNotEmployedCompleted for Apprenticeship id: {completedMessage.ApprenticeshipId}, CorrelationId: {completedMessage.CorrelationId}.");

                var status = completedMessage.NotEmployed
                    ? EmploymentValidationStatus.NotEmployed
                    : EmploymentValidationStatus.Employed;

                var updated = await employmentVerificationService
                    .SetPreEmploymentStatus(completedMessage.CorrelationId, completedMessage.ApprenticeshipId.Value, status)
                    .ConfigureAwait(false);

                if (!updated)
                {
                    logger.LogWarning($"Unable to find an employment verification record for Apprenticeship id: {completedMessage.ApprenticeshipId} and CorrelationId: {completedMessage.CorrelationId}.");
                    return;
                }

                logger.LogInfo($"Employment verification completed for apprenticeship {completedMessage.ApprenticeshipId}. Status updated to {status}.");
            }
            catch (Exception ex)
            {
                logger.LogError($"Error processing VerifyNotEmployedCompleted for Apprenticeship id: {completedMessage?.ApprenticeshipId}. Error: {ex.Message}", ex);
                throw;
            }
        }

        public async Task<List<IncentiveEarning>> FilterIneligibleFirstHiringPaymentEarnings(List<IncentiveEarning> incentiveEarnings)
        {
            //TODO: Check if it would be better to use logger, but given incentive earnings at worst is empty null indicates an issue worth alarm
            if (incentiveEarnings == null)
            {
                throw new ArgumentNullException(nameof(incentiveEarnings));
            }

            var filteredIncentiveEarnings = new List<IncentiveEarning>();
            var apprenticeshipEligibilityDict = new Dictionary<long, bool>();

            foreach (var incentiveEarning in incentiveEarnings)
            {
                if (incentiveEarning.Type != IncentiveEarningType.FirstEmployerHiringPayment)
                {
                    filteredIncentiveEarnings.Add(incentiveEarning);
                    continue;
                }

                if (incentiveEarning.Periods == null)
                {
                    continue;
                }

                var eligibleFirstHiringPaymentPeriods = new List<EarningPeriod>();
                foreach (var period in incentiveEarning.Periods)
                {
                    if (!period.ApprenticeshipId.HasValue) //even necessary? as all should have a value
                    {
                        continue;
                    }

                    var apprenticeshipId = period.ApprenticeshipId.Value;
                    //TODO: Rename
                    //TODO: Do we want a cache/dictionary system to make it easier to process periods with the same apprenticeshipid?
                    if (!apprenticeshipEligibilityDict.TryGetValue(apprenticeshipId, out var eligible))
                    {
                        var verification = await employmentVerificationService
                            .GetByApprenticeshipId(apprenticeshipId)
                            .ConfigureAwait(false);

                        //should verification be throwing null log something?

                        eligible = verification != null
                            && (EmploymentValidationStatus)verification.PreEmploymentStatus == EmploymentValidationStatus.NotEmployed
                            && (EmploymentValidationStatus)verification.FirstHiringGrantStatus == EmploymentValidationStatus.Employed;
                        apprenticeshipEligibilityDict.Add(apprenticeshipId, eligible);
                    }

                    if (eligible)
                    {
                        eligibleFirstHiringPaymentPeriods.Add(period);
                    }
                }

                if (eligibleFirstHiringPaymentPeriods.Any())
                {
                    filteredIncentiveEarnings.Add(new IncentiveEarning
                    {
                        CensusDate = incentiveEarning.CensusDate,
                        Type = incentiveEarning.Type,
                        Periods = eligibleFirstHiringPaymentPeriods.AsReadOnly()
                    });
                }
            }

            return filteredIncentiveEarnings;
        }
    }
}