using Catalog.Infrastructure.Messaging.Consumers;
using Catalog.Tests.Infrastructure.Projection;
using Joseco.Communication.External.Contracts.Services;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Nur.Tricenter.Integration.Messages.Identity;
using Xunit;

namespace Catalog.Tests.Infrastructure.Messaging
{
    public class IdempotentConsumerTests
    {
        private sealed class InnerStub : IIntegrationMessageConsumer<UserPublished>
        {
            public int Calls { get; private set; }

            public Exception? Failure { get; set; }

            public Task HandleAsync(UserPublished message, CancellationToken cancellationToken = default)
            {
                Calls++;
                if (Failure is not null)
                {
                    throw Failure;
                }

                return Task.CompletedTask;
            }
        }

        private static UserPublished NewMessage() =>
            new("correlation-id", "identity")
            {
                UserId = Guid.NewGuid(),
                UserName = "Ana",
                Email = "ana@example.com",
                IsAdministrator = false,
                Scopes = Array.Empty<string>()
            };

        private static (IdempotentConsumer<UserPublished, InnerStub> Consumer, InnerStub Inner, Catalog.Infrastructure.Persistence.StoredModel.StoredDbContext Context) Build()
        {
            var inner = new InnerStub();
            var context = StoredDbContextFactory.Create();
            var logger = NullLogger<IdempotentConsumer<UserPublished, InnerStub>>.Instance;
            return (new IdempotentConsumer<UserPublished, InnerStub>(inner, context, logger), inner, context);
        }

        [Fact]
        public async Task HandleAsync_FirstDelivery_ClaimsTheInboxAndRunsTheInnerConsumer()
        {
            // Arrange
            var (consumer, inner, context) = Build();
            using var _ = context;
            var message = NewMessage();

            // Act
            await consumer.HandleAsync(message);

            // Assert
            Assert.Equal(1, inner.Calls);
            var inbox = Assert.Single(context.InboxMessages);
            Assert.Equal(message.Id, inbox.MessageId);
        }

        [Fact]
        public async Task HandleAsync_DuplicateDelivery_SkipsTheInnerConsumer()
        {
            // Arrange
            var (consumer, inner, context) = Build();
            using var _ = context;
            var message = NewMessage();
            await consumer.HandleAsync(message);

            // Act
            await consumer.HandleAsync(message);

            // Assert
            Assert.Equal(1, inner.Calls);
            Assert.Single(context.InboxMessages);
        }
    }
}
