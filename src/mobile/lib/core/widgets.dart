import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'api.dart';

final dataProvider = FutureProvider.autoDispose.family<dynamic, String>((ref, path) {
  ref.watch(sessionProvider);
  return ref.read(apiProvider).request('GET', path);
});

class DataView extends ConsumerWidget {
  final String path;
  final Widget Function(BuildContext, dynamic) builder;
  const DataView({super.key, required this.path, required this.builder});
  @override
  Widget build(BuildContext context, WidgetRef ref) {
    final data = ref.watch(dataProvider(path));
    return data.when(
      loading: () => const Center(child: Padding(padding: EdgeInsets.all(32), child: CircularProgressIndicator())),
      error: (error, _) => Center(child: Padding(padding: const EdgeInsets.all(20),
        child: Column(mainAxisSize: MainAxisSize.min, children: [
          Text(error is ApiFailure ? error.message : 'Bilgiler alınamadı.'),
          TextButton(onPressed: () => ref.invalidate(dataProvider(path)), child: const Text('Tekrar dene')),
        ]))),
      data: (value) => builder(context, value),
    );
  }
}
class PageFrame extends StatelessWidget {
  final String title;
  final String? subtitle;
  final List<Widget> children;
  final List<Widget>? actions;
  const PageFrame({super.key, required this.title, this.subtitle, required this.children, this.actions});
  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(title: Text(title), actions: actions),
    body: SafeArea(child: Center(child: ConstrainedBox(constraints: const BoxConstraints(maxWidth: 850),
      child: ListView(padding: const EdgeInsets.all(16), children: [
        if (subtitle != null) Padding(padding: const EdgeInsets.only(bottom: 16),
          child: Text(subtitle!, style: Theme.of(context).textTheme.bodyLarge)),
        ...children,
      ])))),
  );
}
class InfoCard extends StatelessWidget {
  final String title;
  final String? text;
  final Widget? child;
  const InfoCard({super.key, required this.title, this.text, this.child});
  @override
  Widget build(BuildContext context) => Card(child: Padding(padding: const EdgeInsets.all(16),
    child: Column(crossAxisAlignment: CrossAxisAlignment.start, children: [
      Text(title, style: Theme.of(context).textTheme.titleLarge),
      if (text != null) Padding(padding: const EdgeInsets.only(top: 8), child: Text(text!)),
      if (child != null) Padding(padding: const EdgeInsets.only(top: 12), child: child!),
    ])));
}
void showError(BuildContext context, Object error) {
  if (!context.mounted) return;
  ScaffoldMessenger.of(context).showSnackBar(SnackBar(
    content: Text(error is ApiFailure ? error.message : 'İşlem tamamlanamadı.')));
}
String dateText(dynamic value) {
  final date = value is String ? DateTime.tryParse(value)?.toLocal() : null;
  if (date == null) return 'Belirtilmedi';
  return '${date.day.toString().padLeft(2, '0')}.${date.month.toString().padLeft(2, '0')}.${date.year}';
}
Map<String, dynamic> asMap(dynamic value) => value is Map ? Map<String, dynamic>.from(value) : {};
List<dynamic> asList(dynamic value) => value is List ? value : [];
