using RoTam.Application;
using RoTam.Infrastructure;

/// <summary>Paket özelliklerinin bu kurulumda gerçekten çalışıp çalışmadığını bağlı servislerden okur.</summary>
public sealed class FeatureStatus(IAiProvider ai, ICvScanner scanner, CvStorage storage, IWhatsAppSender whatsApp, SecretBox box, IConfiguration config)
{
    public bool IsAvailable(string feature) => FeatureAvailability.IsAvailable(feature, ai.IsConfigured && box.IsConfigured,
        storage.IsConfigured && scanner.IsConfigured, CommunicationRules.IsReady(whatsApp, box, config));
}
