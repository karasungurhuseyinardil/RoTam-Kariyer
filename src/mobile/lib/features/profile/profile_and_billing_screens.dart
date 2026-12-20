import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import 'package:in_app_purchase/in_app_purchase.dart';
import '../../core/api.dart';
import '../../core/push.dart';
import '../../core/widgets.dart';

class ProfileScreen extends ConsumerStatefulWidget {
  const ProfileScreen({super.key});
  @override
  ConsumerState<ProfileScreen> createState() => _ProfileScreenState();
}

class _ProfileScreenState extends ConsumerState<ProfileScreen> {
  final _name = TextEditingController();
  final _city = TextEditingController();
  final _skills = TextEditingController();
  final _goal = TextEditingController();
  bool _loaded = false;
  bool _saving = false;

  @override
  void dispose() {
    _name.dispose();
    _city.dispose();
    _skills.dispose();
    _goal.dispose();
    super.dispose();
  }

  Future<void> _save() async {
    if (_name.text.trim().isEmpty) return;
    setState(() => _saving = true);
    try {
      await ref.read(apiProvider).request('PUT', '/me/profile', data: {
        'fullName': _name.text.trim(),
        'city': _city.text.trim().isEmpty ? null : _city.text.trim(),
        'skills': _skills.text.trim().isEmpty ? null : _skills.text.trim(),
        'careerGoal': _goal.text.trim().isEmpty ? null : _goal.text.trim(),
      });
      ref.invalidate(dataProvider('/me/profile'));
      if (mounted) ScaffoldMessenger.of(context).showSnackBar(const SnackBar(content: Text('Profil kaydedildi.')));
    } catch (e) {
      if (mounted) showError(context, e);
    } finally {
      if (mounted) setState(() => _saving = false);
    }
  }

  @override
  Widget build(BuildContext context) {
    return Scaffold(
      appBar: AppBar(title: const Text('Profilim')),
      body: SafeArea(
        child: ListView(
          padding: const EdgeInsets.all(16),
          children: [
            DataView(
              path: '/me/profile',
              builder: (context, raw) {
                final m = asMap(raw);
                if (!_loaded && m.isNotEmpty) {
                  _loaded = true;
                  _name.text = m['fullName']?.toString() ?? '';
                  _city.text = m['city']?.toString() ?? '';
                  _skills.text = m['skills']?.toString() ?? '';
                  _goal.text = m['careerGoal']?.toString() ?? '';
                }
                return Column(
                  crossAxisAlignment: CrossAxisAlignment.stretch,
                  children: [
                    TextField(controller: _name, decoration: const InputDecoration(labelText: 'Ad soyad')),
                    const SizedBox(height: 12),
                    TextField(controller: _city, decoration: const InputDecoration(labelText: 'Şehir')),
                    const SizedBox(height: 12),
                    TextField(controller: _skills, maxLines: 2, decoration: const InputDecoration(labelText: 'Beceriler')),
                    const SizedBox(height: 12),
                    TextField(controller: _goal, maxLines: 2, decoration: const InputDecoration(labelText: 'Kariyer hedefi')),
                    const SizedBox(height: 14),
                    FilledButton(onPressed: _saving ? null : _save, child: Text(_saving ? 'Kaydediliyor…' : 'Profili kaydet')),
                  ],
                );
              },
            ),
            const SizedBox(height: 18),
            Card(
              child: Column(
                children: [
                  ListTile(
                    leading: const Icon(Icons.workspace_premium_outlined),
                    title: const Text('Abonelik ve paketler'),
                    trailing: const Icon(Icons.chevron_right),
                    onTap: () => context.push('/abonelik'),
                  ),
                  ListTile(
                    leading: const Icon(Icons.notifications_outlined),
                    title: const Text('Bildirimler ve cihaz izni'),
                    trailing: const Icon(Icons.chevron_right),
                    onTap: () => context.push('/bildirimler'),
                  ),
                  ListTile(
                    leading: const Icon(Icons.logout, color: Color(0xFFDC5555)),
                    title: const Text('Çıkış yap'),
                    onTap: () => ref.read(sessionProvider.notifier).logout(),
                  ),
                ],
              ),
            ),
          ],
        ),
      ),
    );
  }
}

class NotificationsScreen extends ConsumerWidget {
  const NotificationsScreen({super.key});
  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final push = ref.read(pushServiceProvider);
    return PageFrame(
      title: 'Bildirimler',
      children: [
        InfoCard(
          title: 'Anlık bildirimler',
          text: push.configured ? 'Cihaz push bildirimlerini buradan etkinleştirebilirsin.' : 'Firebase bildirim ayarları bu derlemede yapılandırılmadı.',
          child: push.configured
              ? FilledButton.tonal(
                  onPressed: () async {
                    try {
                      await push.enable();
                      if (context.mounted) ScaffoldMessenger.of(context).showSnackBar(const SnackBar(content: Text('Cihaz bildirimleri açıldı.')));
                    } catch (e) {
                      if (context.mounted) showError(context, e);
                    }
                  },
                  child: const Text('Bildirim izni ver'),
                )
              : null,
        ),
        const SizedBox(height: 12),
        DataView(
          path: '/me/notifications?page=1',
          builder: (context, raw) {
            final items = asList(raw);
            if (items.isEmpty) return const InfoCard(title: 'Bildirim yok', text: 'Yeni bildirimlerin burada görünecek.');
            return Column(
              children: items.map((e) {
                final m = asMap(e);
                return Card(
                  margin: const EdgeInsets.only(bottom: 10),
                  child: ListTile(
                    title: Text(m['title']?.toString() ?? ''),
                    subtitle: Text('${m['body'] ?? ''}\n${dateText(m['createdAt'])}'),
                    isThreeLine: true,
                    trailing: m['readAt'] == null
                        ? TextButton(
                            onPressed: () async {
                              await ref.read(apiProvider).request('PATCH', '/me/notifications/${m['id']}');
                              ref.invalidate(dataProvider('/me/notifications?page=1'));
                            },
                            child: const Text('Okundu'),
                          )
                        : null,
                  ),
                );
              }).toList(),
            );
          },
        ),
      ],
    );
  }
}

class SubscriptionPaywallScreen extends ConsumerStatefulWidget {
  const SubscriptionPaywallScreen({super.key});
  @override
  ConsumerState<SubscriptionPaywallScreen> createState() => _SubscriptionPaywallScreenState();
}

class _SubscriptionPaywallScreenState extends ConsumerState<SubscriptionPaywallScreen> {
  bool? _storeAvailable;

  @override
  void initState() {
    super.initState();
    InAppPurchase.instance.isAvailable().then((v) {
      if (mounted) setState(() => _storeAvailable = v);
    }).catchError((_) {
      if (mounted) setState(() => _storeAvailable = false);
    });
  }

  @override
  Widget build(BuildContext context) {
    return PageFrame(
      title: 'Abonelik ve paketler',
      subtitle: 'Mağaza içi satın almalar App Store / Google Play kurallarına uygun olarak sunucu makbuz doğrulamasıyla etkinleştirilir.',
      children: [
        DataView(
          path: '/me/subscription',
          builder: (context, raw) {
            final subs = asList(raw);
            return InfoCard(
              title: 'Mevcut abonelik',
              text: subs.isEmpty
                  ? 'Aktif veya geçmiş abonelik bulunmuyor.'
                  : 'Durum: ${asMap(subs.first)['status']} · Bitiş: ${dateText(asMap(subs.first)['endDate'])}',
            );
          },
        ),
        const SizedBox(height: 12),
        InfoCard(
          title: 'Mağaza ödeme durumu',
          text: _storeAvailable == true
              ? 'Cihaz mağaza faturalandırması erişilebilir. Sunucu makbuz doğrulama anahtarları yapılandırıldığında satın alma etkinleşir.'
              : 'Bu cihazda veya derlemede uygulama içi mağaza satın alma henüz kullanılamıyor.',
        ),
        const SizedBox(height: 12),
        DataView(
          path: '/plans',
          builder: (context, raw) {
            final plans = asList(raw);
            return Column(
              children: plans.map((e) {
                final p = asMap(e);
                final prices = asList(p['prices']).map((pr) {
                  final pm = asMap(pr);
                  final periodLabel = switch (pm['period']) {
                    'monthly' => 'Aylık',
                    'yearly' => 'Yıllık',
                    'one_time' => 'Tek seferlik (30 gün)',
                    _ => pm['period']?.toString() ?? '',
                  };
                  return '${pm['amount']} ${pm['currency']} / $periodLabel';
                }).join(' · ');
                return Card(
                  margin: const EdgeInsets.only(bottom: 10),
                  child: ListTile(
                    title: Text(p['name']?.toString() ?? '', style: const TextStyle(fontWeight: FontWeight.bold)),
                    subtitle: Text(prices.isEmpty ? 'Fiyat henüz tanımlanmadı' : prices),
                  ),
                );
              }).toList(),
            );
          },
        ),
      ],
    );
  }
}
