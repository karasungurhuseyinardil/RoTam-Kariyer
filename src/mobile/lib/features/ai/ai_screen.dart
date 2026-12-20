import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import '../../core/api.dart';
import '../../core/widgets.dart';

class AiChatScreen extends ConsumerStatefulWidget {
  const AiChatScreen({super.key});
  @override
  ConsumerState<AiChatScreen> createState() => _AiChatScreenState();
}

class _AiChatScreenState extends ConsumerState<AiChatScreen> {
  String? _conversationId;
  final _msg = TextEditingController();
  bool _sending = false;

  @override
  void dispose() {
    _msg.dispose();
    super.dispose();
  }

  Future<void> _grantConsent(String providerId) async {
    try {
      await ref.read(apiProvider).request('PUT', '/me/ai/consent', data: {'providerId': providerId, 'granted': true});
      ref.invalidate(dataProvider('/me/ai/consent'));
    } catch (e) {
      if (mounted) showError(context, e);
    }
  }

  Future<void> _createConversation() async {
    try {
      final res = asMap(await ref.read(apiProvider).request('POST', '/me/conversations'));
      setState(() => _conversationId = res['id']?.toString());
      ref.invalidate(dataProvider('/me/conversations'));
    } catch (e) {
      if (mounted) showError(context, e);
    }
  }

  Future<void> _send() async {
    final text = _msg.text.trim();
    if (text.isEmpty || _conversationId == null) return;
    setState(() => _sending = true);
    try {
      await ref.read(apiProvider).request('POST', '/me/conversations/$_conversationId/messages', data: {'message': text});
      _msg.clear();
      ref.invalidate(dataProvider('/me/conversations/$_conversationId/messages'));
    } catch (e) {
      if (mounted) showError(context, e);
    } finally {
      if (mounted) setState(() => _sending = false);
    }
  }

  @override
  Widget build(BuildContext context) {
    return Scaffold(
      appBar: AppBar(title: const Text('RoTam AI')),
      body: SafeArea(
        child: ListView(
          padding: const EdgeInsets.all(16),
          children: [
            DataView(
              path: '/me/ai/consent',
              builder: (context, raw) {
                final c = asMap(raw);
                if (c['configured'] != true) {
                  return const InfoCard(title: 'AI sağlayıcısı yapılandırılmadı', text: 'Sunucuda AI anahtarları etkinleştirildiğinde RoTam AI aktif olur.');
                }
                if (c['granted'] != true) {
                  return InfoCard(
                    title: 'AI veri aktarımı onayı',
                    text: 'Sağlayıcı: ${c['providerName']}. Kariyer ve KPSS profil bilgilerinin sohbet sırasında aktarılmasını onaylayın.',
                    child: FilledButton(
                      onPressed: () => _grantConsent(c['providerId'].toString()),
                      child: const Text('Onayla ve devam et'),
                    ),
                  );
                }
                return Column(
                  crossAxisAlignment: CrossAxisAlignment.stretch,
                  children: [
                    Row(
                      mainAxisAlignment: MainAxisAlignment.spaceBetween,
                      children: [
                        Text('Sohbetler', style: Theme.of(context).textTheme.titleMedium),
                        FilledButton.tonal(onPressed: _createConversation, child: const Text('Yeni sohbet')),
                      ],
                    ),
                    const SizedBox(height: 10),
                    DataView(
                      path: '/me/conversations',
                      builder: (context, convRaw) {
                        final convs = asList(convRaw);
                        if (convs.isEmpty) return const InfoCard(title: 'Sohbet yok', text: 'Yeni sohbet başlatarak RoTam AI ile konuşabilirsin.');
                        _conversationId ??= asMap(convs.first)['id']?.toString();
                        return Column(
                          crossAxisAlignment: CrossAxisAlignment.stretch,
                          children: [
                            if (_conversationId != null)
                              DataView(
                                path: '/me/conversations/$_conversationId/messages',
                                builder: (context, msgRaw) {
                                  final msgs = asList(msgRaw);
                                  return Column(
                                    children: msgs.map((m) {
                                      final row = asMap(m);
                                      final own = row['role'] == 'user';
                                      final scheme = Theme.of(context).colorScheme;
                                      return Align(
                                        alignment: own ? Alignment.centerRight : Alignment.centerLeft,
                                        child: Card(
                                          color: own ? scheme.primaryContainer : scheme.surfaceContainerHighest,
                                          margin: const EdgeInsets.only(bottom: 8),
                                          child: Padding(
                                            padding: const EdgeInsets.all(12),
                                            child: Text(row['content']?.toString() ?? '',
                                              style: TextStyle(color: own ? scheme.onPrimaryContainer : scheme.onSurface)),
                                          ),
                                        ),
                                      );
                                    }).toList(),
                                  );
                                },
                              ),
                            const SizedBox(height: 12),
                            Row(
                              children: [
                                Expanded(child: TextField(controller: _msg, decoration: const InputDecoration(hintText: 'Kariyer sorunu yaz…'))),
                                const SizedBox(width: 8),
                                IconButton.filled(onPressed: _sending ? null : _send, icon: const Icon(Icons.send)),
                              ],
                            ),
                          ],
                        );
                      },
                    ),
                  ],
                );
              },
            ),
          ],
        ),
      ),
    );
  }
}
