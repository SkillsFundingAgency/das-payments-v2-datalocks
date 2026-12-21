using SFA.DAS.CommitmentsV2.Messages.Events;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace SFA.DAS.Payments.DataLocks.Tests.Specs.Handlers
{
    internal class ApprenticeshipPausedEventHandler : IHandleMessages<ApprenticeshipPausedEvent>
    {
        public Task Handle(ApprenticeshipPausedEvent message, IMessageHandlerContext context)
        {
            throw new NotImplementedException();
        }
    }
}
