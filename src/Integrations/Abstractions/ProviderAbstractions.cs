namespace URGuru.Integrations.Abstractions;

public interface IPaymentGateway
{
    // Bound during payment provider selection (manual refunds, webhook reconciliation).
}

public interface ILiveVideoProvider
{
    // Bound during live video provider selection (no automatic recording).
}

public interface IPrivateStorageProvider
{
    // Protected storage for teacher NIC and academic credentials.
}

public interface IEmailNotificationSender
{
    // Contact verification and notifications.
}
