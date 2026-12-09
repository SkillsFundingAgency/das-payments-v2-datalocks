using SFA.DAS.EmploymentVerificationService.Messages.Learner.Events;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace SFA.DAS.Payments.DataLocks.Tests.Specs.Handlers
{
    internal class VerifyNotEmployedFailedHandler : IHandleMessages<VerifyNotEmployedFailed>
    {
        public Task Handle(VerifyNotEmployedFailed message, IMessageHandlerContext context)
        {
            throw new NotImplementedException();
        }
    }
}
