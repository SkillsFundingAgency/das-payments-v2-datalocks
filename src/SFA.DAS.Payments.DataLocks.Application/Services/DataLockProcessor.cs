using AutoMapper;
using SFA.DAS.Payments.Application.Messaging;
using SFA.DAS.Payments.DataLocks.Application.Interfaces;
using SFA.DAS.Payments.DataLocks.Domain.Services.CourseValidation;
using SFA.DAS.Payments.DataLocks.Domain.Services.LearnerMatching;
using SFA.DAS.Payments.DataLocks.Messages.Events;
using SFA.DAS.Payments.EarningEvents.Messages.Events;
using SFA.DAS.Payments.Messages.Common.Events;
using SFA.DAS.Payments.Model.Core;
using SFA.DAS.Payments.Model.Core.Entities;
using SFA.DAS.Payments.Model.Core.Incentives;
using SFA.DAS.Payments.Model.Core.OnProgramme;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace SFA.DAS.Payments.DataLocks.Application.Services
{
    public class DataLockProcessor : IDataLockProcessor
    {
        private readonly IMapper mapper;
        private readonly ILearnerMatcher learnerMatcher;
        private readonly IOnProgrammeAndIncentiveEarningPeriodsValidationProcessor onProgrammeAndIncentiveEarningPeriodsValidationProcessor;
        private readonly IFunctionalSkillEarningPeriodsValidationProcessor functionalSkillEarningPeriodsValidationProcessor;
        private readonly IDuplicateEarningEventService duplicateEarningEventService;

        public DataLockProcessor(IMapper mapper, ILearnerMatcher learnerMatcher,
            IOnProgrammeAndIncentiveEarningPeriodsValidationProcessor onProgrammeAndIncentiveEarningPeriodsValidationProcessor,
            IFunctionalSkillEarningPeriodsValidationProcessor functionalSkillEarningPeriodsValidationProcessor,
            IDuplicateEarningEventService duplicateEarningEventService)
        {
            this.mapper = mapper;
            this.learnerMatcher = learnerMatcher;
            this.onProgrammeAndIncentiveEarningPeriodsValidationProcessor = onProgrammeAndIncentiveEarningPeriodsValidationProcessor;
            this.functionalSkillEarningPeriodsValidationProcessor = functionalSkillEarningPeriodsValidationProcessor;
            this.duplicateEarningEventService = duplicateEarningEventService ?? throw new ArgumentNullException(nameof(duplicateEarningEventService));
        }

        public async Task<List<DataLockEvent>> GetPaymentEvents(ApprenticeshipContractType1EarningEvent earningEvent, CancellationToken cancellationToken)
        {
            var dataLockEvents = new List<DataLockEvent>();

            if (await duplicateEarningEventService.IsDuplicate(earningEvent, cancellationToken)
                .ConfigureAwait(false))
            {
                return dataLockEvents;
            }

            var learnerMatchResult = await learnerMatcher.MatchLearner(earningEvent.Ukprn, earningEvent.Learner.Uln).ConfigureAwait(false);
            if (learnerMatchResult.DataLockErrorCode.HasValue)
            {
                var nonPayableEvent =
                    mapper.Map<EarningFailedDataLockMatching>(earningEvent);

                dataLockEvents = CreateDataLockEvents(nonPayableEvent, learnerMatchResult.DataLockErrorCode.Value);
                return dataLockEvents;
            }

            var apprenticeshipsForUln = learnerMatchResult.Apprenticeships;

            var onProgrammeEarning =
                GetOnProgrammeEarnings(
                    earningEvent.Ukprn,
                    earningEvent.Learner.Uln,
                    earningEvent.PriceEpisodes,
                    earningEvent.OnProgrammeEarnings,
                    earningEvent.LearningAim,
                    earningEvent.CollectionYear,
                    apprenticeshipsForUln);

            var incentiveEarnings = GetIncentiveEarnings(
                    earningEvent.Ukprn,
                    earningEvent.Learner.Uln,
                    earningEvent.PriceEpisodes,
                    earningEvent.IncentiveEarnings,
                    earningEvent.LearningAim,
                    earningEvent.CollectionYear,
                    apprenticeshipsForUln);

            if (onProgrammeEarning.validOnProgEarnings.Any())
            {
                var payableEarningEvent = mapper.Map<PayableEarningEvent>(earningEvent);
                payableEarningEvent.OnProgrammeEarnings = onProgrammeEarning.validOnProgEarnings;
                payableEarningEvent.IncentiveEarnings = incentiveEarnings.validIncentiveEarnings;
                dataLockEvents.Add(payableEarningEvent);
            }

            if (onProgrammeEarning.invalidOnProgEarnings.Any())
            {
                var earningFailedDataLockEvent = mapper.Map<EarningFailedDataLockMatching>(earningEvent);
                earningFailedDataLockEvent.OnProgrammeEarnings = onProgrammeEarning.invalidOnProgEarnings;
                earningFailedDataLockEvent.IncentiveEarnings = incentiveEarnings.invalidIncentiveEarning;
                dataLockEvents.Add(earningFailedDataLockEvent);
            }

            return dataLockEvents;
        }

        public async Task<List<FunctionalSkillDataLockEvent>> GetFunctionalSkillPaymentEvents(
            Act1FunctionalSkillEarningsEvent earningEvent, CancellationToken cancellationToken)
        {
            var dataLockEvents = new List<FunctionalSkillDataLockEvent>();
            if (await duplicateEarningEventService.IsDuplicate(earningEvent, cancellationToken)
                .ConfigureAwait(false))
            {
                return dataLockEvents;
            }

            var learnerMatchResult = await learnerMatcher.MatchLearner(earningEvent.Ukprn, earningEvent.Learner.Uln).ConfigureAwait(false);
            if (learnerMatchResult.DataLockErrorCode.HasValue)
            {
                dataLockEvents = CreateDataLockEvents(earningEvent, learnerMatchResult.DataLockErrorCode.Value);
                return dataLockEvents;
            }

            var apprenticeshipsForUln = learnerMatchResult.Apprenticeships;
            var functionalSkillEarnings = GetFunctionalSkillEarnings(earningEvent, apprenticeshipsForUln);

            if (functionalSkillEarnings.validEarnings.Any())
            {
                var payableEarningEvent = mapper.Map<PayableFunctionalSkillEarningEvent>(earningEvent);
                payableEarningEvent.Earnings = functionalSkillEarnings.validEarnings.AsReadOnly();
                dataLockEvents.Add(payableEarningEvent);
            }

            if (functionalSkillEarnings.invalidEarnings.Any())
            {
                var earningFailedDataLockEvent = mapper.Map<FunctionalSkillEarningFailedDataLockMatching>(earningEvent);
                earningFailedDataLockEvent.Earnings = functionalSkillEarnings.invalidEarnings.AsReadOnly();
                dataLockEvents.Add(earningFailedDataLockEvent);
            }

            return dataLockEvents;
        }

        private List<FunctionalSkillDataLockEvent> CreateDataLockEvents(IPaymentsEvent earningEvent, DataLockErrorCode dataLockErrorCode)
        {
            var dataLockEvents = new List<FunctionalSkillDataLockEvent>();
            var nonPayableEarning = mapper.Map<FunctionalSkillEarningFailedDataLockMatching>(earningEvent);

            foreach (var onProgrammeEarning in nonPayableEarning.Earnings)
            {
                foreach (var period in onProgrammeEarning.Periods)
                {
                    period.DataLockFailures = new List<DataLockFailure>
                    {
                        new DataLockFailure
                        {
                            DataLockError = dataLockErrorCode
                        }
                    };
                }
            }

            if (nonPayableEarning.Earnings.Any())
            {
                dataLockEvents.Add(nonPayableEarning);
            }

            return dataLockEvents;
        }

        private (List<FunctionalSkillEarning> validEarnings, List<FunctionalSkillEarning> invalidEarnings) GetFunctionalSkillEarnings(
            Act1FunctionalSkillEarningsEvent earningEvent, List<ApprenticeshipModel> apprenticeshipsForUln)
        {
            var validEarnings = new List<FunctionalSkillEarning>();
            var invalidEarnings = new List<FunctionalSkillEarning>();

            foreach (var functionalSkillEarning in earningEvent.Earnings)
            {
                var validationResult = functionalSkillEarningPeriodsValidationProcessor
                    .ValidatePeriods(earningEvent.Ukprn,
                        earningEvent.Learner.Uln,
                        functionalSkillEarning.Periods.ToList(),
                        (TransactionType)functionalSkillEarning.Type,
                        apprenticeshipsForUln,
                        earningEvent.LearningAim,
                        earningEvent.CollectionYear);

                if (validationResult.ValidPeriods.Any())
                {
                    validEarnings.Add(CreateFunctionalSkillEarning(functionalSkillEarning, validationResult.ValidPeriods));
                }

                if (validationResult.InValidPeriods.Any())
                {
                    invalidEarnings.Add(CreateFunctionalSkillEarning(functionalSkillEarning, validationResult.InValidPeriods));
                }
            }

            return (validEarnings, invalidEarnings);
        }

        private static OnProgrammeEarning CreateOnProgrammeEarning(OnProgrammeEarning onProgrammeEarning, List<EarningPeriod> periods)
        {
            return new OnProgrammeEarning
            {
                CensusDate = onProgrammeEarning.CensusDate,
                Type = onProgrammeEarning.Type,
                Periods = periods.AsReadOnly()
            };
        }

        private static IncentiveEarning CreateIncentiveEarning(IncentiveEarning incentiveEarning, List<EarningPeriod> periods)
        {
            return new IncentiveEarning
            {
                CensusDate = incentiveEarning.CensusDate,
                Type = incentiveEarning.Type,
                Periods = periods.AsReadOnly()
            };
        }

        private static FunctionalSkillEarning CreateFunctionalSkillEarning(FunctionalSkillEarning functionalSkillEarning, List<EarningPeriod> periods)
        {
            return new FunctionalSkillEarning
            {
                Type = functionalSkillEarning.Type,
                Periods = periods.AsReadOnly()
            };
        }

        public async Task<List<DataLockEvent>> GetPaymentEvents(GSLApprenticeshipEarningsEvent earningEvent, CancellationToken cancellationToken)
        {
            var dataLockEvents = new List<DataLockEvent>();

            if (await duplicateEarningEventService.IsDuplicate(earningEvent, cancellationToken).ConfigureAwait(false))
            {
                return dataLockEvents;
            }

            var learnerMatchResult = await learnerMatcher.MatchLearner(earningEvent.Ukprn, earningEvent.Learner.Uln).ConfigureAwait(false);

            if (learnerMatchResult.DataLockErrorCode.HasValue)
            {
                var nonPayableEvent =
                    mapper.Map<EarningFailedDataLockMatching>(earningEvent);

                dataLockEvents = CreateDataLockEvents(nonPayableEvent, learnerMatchResult.DataLockErrorCode.Value);
                return dataLockEvents;
            }

            var apprenticeshipsForUln = learnerMatchResult.Apprenticeships;

            var onProgrammeEarning = GetOnProgrammeEarnings(
                earningEvent.Ukprn,
                earningEvent.Learner.Uln,
                earningEvent.PriceEpisodes,
                earningEvent.OnProgrammeEarnings,
                earningEvent.LearningAim,
                earningEvent.CollectionYear,
                apprenticeshipsForUln);

            var incentiveEarnings = GetIncentiveEarnings(
                earningEvent.Ukprn,
                earningEvent.Learner.Uln,
                earningEvent.PriceEpisodes,
                earningEvent.IncentiveEarnings,
                earningEvent.LearningAim,
                earningEvent.CollectionYear,
                apprenticeshipsForUln);

            if (onProgrammeEarning.validOnProgEarnings.Any())
            {
                var payableEvent = mapper.Map<PayableEarningEvent>(earningEvent);
                payableEvent.OnProgrammeEarnings = onProgrammeEarning.validOnProgEarnings;
                payableEvent.IncentiveEarnings = incentiveEarnings.validIncentiveEarnings;
                dataLockEvents.Add(payableEvent);
            }

            if (onProgrammeEarning.invalidOnProgEarnings.Any())
            {
                var nonPayableEvent = mapper.Map<EarningFailedDataLockMatching>(earningEvent);

                nonPayableEvent.OnProgrammeEarnings = onProgrammeEarning.invalidOnProgEarnings;
                nonPayableEvent.IncentiveEarnings = incentiveEarnings.invalidIncentiveEarning;

                dataLockEvents.Add(nonPayableEvent);
            }

            return dataLockEvents;
        }

        private (List<OnProgrammeEarning> validOnProgEarnings, List<OnProgrammeEarning> invalidOnProgEarnings)
            GetOnProgrammeEarnings(long ukprn, long uln, List<PriceEpisode> priceEpisodes,
                IEnumerable<OnProgrammeEarning> earnings, LearningAim learningAim, int collectionYear,
                List<ApprenticeshipModel> apprenticeshipsForUln)
        {
            var validOnProgEarnings = new List<OnProgrammeEarning>();
            var invalidOnProgEarnings = new List<OnProgrammeEarning>();

            foreach (var onProgrammeEarning in earnings)
            {
                var validationResult = onProgrammeAndIncentiveEarningPeriodsValidationProcessor
                    .ValidatePeriods(
                        ukprn,
                        uln,
                        priceEpisodes,
                        onProgrammeEarning.Periods.ToList(),
                        (TransactionType)onProgrammeEarning.Type,
                        apprenticeshipsForUln,
                        learningAim,
                        collectionYear);

                if (validationResult.ValidPeriods.Any())
                {
                    validOnProgEarnings.Add(CreateOnProgrammeEarning(onProgrammeEarning, validationResult.ValidPeriods));
                }

                if (validationResult.InValidPeriods.Any())
                {
                    invalidOnProgEarnings.Add(CreateOnProgrammeEarning(onProgrammeEarning, validationResult.InValidPeriods));
                }
            }

            return (validOnProgEarnings, invalidOnProgEarnings);
        }

        private (List<IncentiveEarning> validIncentiveEarnings, List<IncentiveEarning> invalidIncentiveEarning)
            GetIncentiveEarnings(long ukprn, long uln, List<PriceEpisode> priceEpisodes,
                IEnumerable<IncentiveEarning> earnings, LearningAim learningAim, int collectionYear,
                List<ApprenticeshipModel> apprenticeshipsForUln)
        {
            var validIncentiveEarnings = new List<IncentiveEarning>();
            var invalidIncentiveEarning = new List<IncentiveEarning>();

            foreach (var incentiveEarning in earnings)
            {
                var validationResult = onProgrammeAndIncentiveEarningPeriodsValidationProcessor
                    .ValidatePeriods(
                        ukprn,
                        uln,
                        priceEpisodes,
                        incentiveEarning.Periods.ToList(),
                        (TransactionType)incentiveEarning.Type,
                        apprenticeshipsForUln,
                        learningAim,
                        collectionYear);

                if (validationResult.ValidPeriods.Any())
                {
                    validIncentiveEarnings.Add(
                        CreateIncentiveEarning(incentiveEarning, validationResult.ValidPeriods));
                }

                if (validationResult.InValidPeriods.Any())
                {
                    invalidIncentiveEarning.Add(
                        CreateIncentiveEarning(incentiveEarning, validationResult.InValidPeriods));
                }
            }

            return (validIncentiveEarnings, invalidIncentiveEarning);
        }

        private static List<DataLockEvent> CreateDataLockEvents(EarningFailedDataLockMatching nonPayableEvent, DataLockErrorCode dataLockErrorCode)
        {
            AddDataLockFailures(
                nonPayableEvent.OnProgrammeEarnings.SelectMany(earning => earning.Periods),
                dataLockErrorCode);

            AddDataLockFailures(
                nonPayableEvent.IncentiveEarnings.SelectMany(earning => earning.Periods),
                dataLockErrorCode);

            var dataLockEvents = new List<DataLockEvent>();

            if (nonPayableEvent.OnProgrammeEarnings.Any() || nonPayableEvent.IncentiveEarnings.Any())
            {
                dataLockEvents.Add(nonPayableEvent);
            }

            return dataLockEvents;
        }

        private static void AddDataLockFailures(IEnumerable<EarningPeriod> periods, DataLockErrorCode dataLockErrorCode)
        {
            foreach (var period in periods)
            {
                period.DataLockFailures = new List<DataLockFailure>
                {
                    new DataLockFailure
                    {
                        DataLockError = dataLockErrorCode
                    }
                };
            }
        }
    }
}
