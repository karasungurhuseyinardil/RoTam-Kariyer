namespace RoTam.Application;

/// <summary>Paketlerde yer alan ama dış servis bağlanmadan çalışmayan özellikler; arayüz bunları "Yakında" diye gösterir.</summary>
public static class FeatureAvailability
{
    private static readonly HashSet<string> NeedsAi = ["cv_analysis", "ai_chat", "roadmap", "interview", "career_report", "whatsapp"];

    public static bool IsAvailable(string feature, bool aiReady, bool cvReady, bool whatsAppReady) =>
        (aiReady || !NeedsAi.Contains(feature))
        && (cvReady || feature != "cv_analysis")
        && (whatsAppReady || feature != "whatsapp");
}
