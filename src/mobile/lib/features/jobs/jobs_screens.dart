import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import 'package:url_launcher/url_launcher.dart';
import '../../core/api.dart';
import '../../core/widgets.dart';

class JobDiscoverScreen extends ConsumerStatefulWidget {
  const JobDiscoverScreen({super.key});
  @override
  ConsumerState<JobDiscoverScreen> createState() => _JobDiscoverScreenState();
}

class _JobDiscoverScreenState extends ConsumerState<JobDiscoverScreen> {
  String _kind = 'ozel';
  String _q = '';
  String _city = '';
  final _qCtrl = TextEditingController();
  final _cityCtrl = TextEditingController();

  @override
  void dispose() {
    _qCtrl.dispose();
    _cityCtrl.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) {
    final params = Uri(queryParameters: {
      'page': '1',
      'size': '20',
      if (_q.isNotEmpty) 'q': _q,
      if (_city.isNotEmpty) 'city': _city,
    }).query;
    final path = '${_kind == 'kamu' ? '/public-jobs' : '/jobs'}?$params';

    return Scaffold(
      appBar: AppBar(title: const Text('İlan keşfi')),
      body: SafeArea(
        child: ListView(
          padding: const EdgeInsets.all(16),
          children: [
            SegmentedButton<String>(
              segments: const [
                ButtonSegment(value: 'ozel', label: Text('Özel sektör'), icon: Icon(Icons.business_center_outlined)),
                ButtonSegment(value: 'kamu', label: Text('Kamu ve KPSS'), icon: Icon(Icons.account_balance_outlined)),
              ],
              selected: {_kind},
              onSelectionChanged: (v) => setState(() => _kind = v.first),
            ),
            const SizedBox(height: 12),
            Row(
              children: [
                Expanded(child: TextField(controller: _qCtrl, decoration: const InputDecoration(hintText: 'Unvan veya kurum'))),
                const SizedBox(width: 8),
                Expanded(child: TextField(controller: _cityCtrl, decoration: const InputDecoration(hintText: 'Şehir'))),
                const SizedBox(width: 8),
                IconButton.filled(
                  onPressed: () => setState(() {
                    _q = _qCtrl.text.trim();
                    _city = _cityCtrl.text.trim();
                  }),
                  icon: const Icon(Icons.search),
                ),
              ],
            ),
            const SizedBox(height: 16),
            DataView(
              path: path,
              builder: (context, raw) {
                final map = asMap(raw);
                final items = asList(map['items']);
                if (items.isEmpty) {
                  return const InfoCard(title: 'İlan bulunamadı', text: 'Bu kategoride aktif ilan bulunmuyor.');
                }
                return Column(
                  children: items.map((item) {
                    final j = asMap(item);
                    final org = (j['company'] ?? j['institution'] ?? '').toString();
                    final loc = (j['location'] ?? j['city'] ?? '').toString();
                    return Card(
                      margin: const EdgeInsets.only(bottom: 12),
                      child: ListTile(
                        title: Text(j['title']?.toString() ?? '', style: const TextStyle(fontWeight: FontWeight.w600)),
                        subtitle: Text('$org · $loc\nSon kontrol: ${dateText(j['lastVerifiedAt'])}'),
                        isThreeLine: true,
                        trailing: const Icon(Icons.chevron_right),
                        onTap: () => context.push('/ilanlar/$_kind/${j['id']}'),
                      ),
                    );
                  }).toList(),
                );
              },
            ),
          ],
        ),
      ),
    );
  }
}

class JobDetailScreen extends ConsumerStatefulWidget {
  final String kind;
  final String id;
  const JobDetailScreen({super.key, required this.kind, required this.id});
  @override
  ConsumerState<JobDetailScreen> createState() => _JobDetailScreenState();
}

class _JobDetailScreenState extends ConsumerState<JobDetailScreen> {
  Map<String, dynamic>? _eligibility;
  bool _busy = false;

  Future<void> _saveJob() async {
    setState(() => _busy = true);
    try {
      await ref.read(apiProvider).request('POST', '/me/saved-jobs', data: {
        'kind': widget.kind == 'kamu' ? 'Public' : 'Private',
        'jobId': widget.id,
      });
      if (mounted) ScaffoldMessenger.of(context).showSnackBar(const SnackBar(content: Text('İlan kaydedildi.')));
    } catch (e) {
      if (mounted) showError(context, e);
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  Future<void> _trackApplication() async {
    setState(() => _busy = true);
    try {
      await ref.read(apiProvider).request('POST', '/me/applications', data: {
        'kind': widget.kind == 'kamu' ? 'Public' : 'Private',
        'jobId': widget.id,
        'status': 'Draft',
      });
      if (mounted) ScaffoldMessenger.of(context).showSnackBar(const SnackBar(content: Text('Başvuru takibine eklendi.')));
    } catch (e) {
      if (mounted) showError(context, e);
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  Future<void> _checkKpss() async {
    setState(() => _busy = true);
    try {
      final res = await ref.read(apiProvider).request('GET', '/me/kpss-eligibility/${widget.id}');
      if (mounted) setState(() => _eligibility = asMap(res));
    } catch (e) {
      if (mounted) showError(context, e);
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  @override
  Widget build(BuildContext context) {
    final path = '${widget.kind == 'kamu' ? '/public-jobs' : '/jobs'}/${widget.id}';
    return PageFrame(
      title: 'İlan detayı',
      children: [
        DataView(
          path: path,
          builder: (context, raw) {
            final data = asMap(raw);
            final job = asMap(data['job']);
            final url = job['originalUrl']?.toString();
            return Column(
              crossAxisAlignment: CrossAxisAlignment.stretch,
              children: [
                InfoCard(
                  title: job['title']?.toString() ?? '',
                  text: '${job['company'] ?? job['institution'] ?? ''}\n${job['location'] ?? job['city'] ?? ''}\nKaynak: ${data['source'] ?? ''}\nSon kontrol: ${dateText(job['lastVerifiedAt'])}',
                ),
                const SizedBox(height: 12),
                if (job['description'] != null)
                  InfoCard(title: 'Açıklama', text: job['description'].toString()),
                if (data['isOpen'] == false)
                  const InfoCard(title: 'Bu ilan kapandı', text: 'Bilgiler geçmiş kayıt olarak gösteriliyor.')
                else if (job['applyContact'] != null)
                  InfoCard(title: 'Başvuru', text: job['applyContact'].toString()),
                if (widget.kind == 'kamu') ...[
                  const SizedBox(height: 12),
                  InfoCard(
                    title: 'KPSS ve kadro bilgileri',
                    text: 'Puan türü: ${job['scoreType'] ?? 'Belirtilmedi'}\nMinimum puan: ${job['minimumScore'] ?? 'Belirtilmedi'}\nGeçmiş taban puan: ${job['historicalBaseScore'] ?? 'Belirtilmedi'}\n(Geçmiş taban puan atama garantisi vermez.)',
                    child: FilledButton.tonal(
                      onPressed: _busy ? null : _checkKpss,
                      child: const Text('Uygunluğumu değerlendir'),
                    ),
                  ),
                ],
                if (_eligibility != null) ...[
                  const SizedBox(height: 12),
                  InfoCard(
                    title: 'Uygunluk: ${_eligibility!['status']}',
                    text: asList(_eligibility!['checks']).map((c) {
                      final m = asMap(c);
                      return '• ${m['requirement']}: ${m['explanation']}';
                    }).join('\n'),
                  ),
                ],
                const SizedBox(height: 14),
                Wrap(
                  spacing: 10,
                  runSpacing: 10,
                  children: [
                    if (url != null && url.startsWith('https://'))
                      FilledButton.icon(
                        onPressed: () => launchUrl(Uri.parse(url), mode: LaunchMode.externalApplication),
                        icon: const Icon(Icons.open_in_new),
                        label: const Text('Orijinal ilanı aç'),
                      ),
                    OutlinedButton.icon(onPressed: _busy ? null : _saveJob, icon: const Icon(Icons.bookmark_add_outlined), label: const Text('Kaydet')),
                    OutlinedButton.icon(onPressed: _busy ? null : _trackApplication, icon: const Icon(Icons.playlist_add_check), label: const Text('Başvuruya ekle')),
                  ],
                ),
              ],
            );
          },
        ),
      ],
    );
  }
}

class SavedJobsScreen extends ConsumerWidget {
  const SavedJobsScreen({super.key});
  @override
  Widget build(BuildContext context, WidgetRef ref) {
    return PageFrame(
      title: 'Kayıtlı ilanlar',
      children: [
        DataView(
          path: '/me/saved-jobs',
          builder: (context, raw) {
            final items = asList(raw);
            if (items.isEmpty) return const InfoCard(title: 'Kayıtlı ilan yok', text: 'İlan detayından kaydettiğin ilanlar burada listelenir.');
            return Column(
              children: items.map((e) {
                final m = asMap(e);
                return Card(
                  margin: const EdgeInsets.only(bottom: 10),
                  child: ListTile(
                    title: Text(m['title']?.toString() ?? ''),
                    subtitle: Text('${m['organization'] ?? ''} · ${m['location'] ?? ''}'),
                    trailing: IconButton(
                      icon: const Icon(Icons.delete_outline),
                      onPressed: () async {
                        try {
                          await ref.read(apiProvider).request('DELETE', '/me/saved-jobs/${m['id']}');
                          ref.invalidate(dataProvider('/me/saved-jobs'));
                        } catch (err) {
                          if (context.mounted) showError(context, err);
                        }
                      },
                    ),
                    onTap: () => context.push('/ilanlar/${m['kind'] == 'Public' ? 'kamu' : 'ozel'}/${m['jobId']}'),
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

class ApplicationsScreen extends ConsumerWidget {
  const ApplicationsScreen({super.key});
  @override
  Widget build(BuildContext context, WidgetRef ref) {
    return PageFrame(
      title: 'Başvurularım',
      children: [
        DataView(
          path: '/me/applications',
          builder: (context, raw) {
            final items = asList(raw);
            if (items.isEmpty) return const InfoCard(title: 'Başvuru yok', text: 'İlan detayından başvurularını takibe alabilirsin.');
            return Column(
              children: items.map((e) {
                final m = asMap(e);
                return Card(
                  margin: const EdgeInsets.only(bottom: 10),
                  child: ListTile(
                    title: Text(m['title']?.toString() ?? ''),
                    subtitle: Text('${m['organization'] ?? ''} · Durum: ${m['status'] ?? ''}'),
                    onTap: () => context.push('/ilanlar/${m['kind'] == 'Public' ? 'kamu' : 'ozel'}/${m['jobId']}'),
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
