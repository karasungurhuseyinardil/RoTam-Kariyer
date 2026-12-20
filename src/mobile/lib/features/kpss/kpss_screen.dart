import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import '../../core/api.dart';
import '../../core/widgets.dart';

class KpssScreen extends ConsumerStatefulWidget {
  const KpssScreen({super.key});
  @override
  ConsumerState<KpssScreen> createState() => _KpssScreenState();
}

class _KpssScreenState extends ConsumerState<KpssScreen> {
  final _dept = TextEditingController();
  final _codes = TextEditingController();
  final _cities = TextEditingController();
  final _scoreType = TextEditingController(text: 'P3');
  final _scoreYear = TextEditingController(text: '${DateTime.now().year}');
  final _scoreVal = TextEditingController();
  String _edu = 'Bachelor';
  bool _loaded = false;
  bool _saving = false;

  @override
  void dispose() {
    _dept.dispose();
    _codes.dispose();
    _cities.dispose();
    _scoreType.dispose();
    _scoreYear.dispose();
    _scoreVal.dispose();
    super.dispose();
  }

  Future<void> _save() async {
    setState(() => _saving = true);
    try {
      final scores = <Map<String, dynamic>>[];
      final sVal = double.tryParse(_scoreVal.text.trim());
      final sYear = int.tryParse(_scoreYear.text.trim());
      if (_scoreType.text.trim().isNotEmpty && sVal != null && sYear != null) {
        scores.add({'scoreType': _scoreType.text.trim().toUpperCase(), 'examYear': sYear, 'score': sVal});
      }
      await ref.read(apiProvider).request('PUT', '/me/kpss-profile', data: {
        'educationLevel': _edu,
        'department': _dept.text.trim().isEmpty ? null : _dept.text.trim(),
        'qualificationCodes': _codes.text.split(',').map((e) => e.trim()).where((e) => e.isNotEmpty).toList(),
        'qualificationCodesComplete': false,
        'preferredCities': _cities.text.split(',').map((e) => e.trim()).where((e) => e.isNotEmpty).toList(),
        'preferredInstitutions': <String>[],
        'scores': scores,
      });
      ref.invalidate(dataProvider('/me/kpss-profile'));
      if (mounted) ScaffoldMessenger.of(context).showSnackBar(const SnackBar(content: Text('KPSS profili kaydedildi.')));
    } catch (e) {
      if (mounted) showError(context, e);
    } finally {
      if (mounted) setState(() => _saving = false);
    }
  }

  @override
  Widget build(BuildContext context) {
    return Scaffold(
      appBar: AppBar(title: const Text('KPSS modülü')),
      body: SafeArea(
        child: ListView(
          padding: const EdgeInsets.all(16),
          children: [
            DataView(
              path: '/me/kpss-profile',
              builder: (context, raw) {
                final m = asMap(raw);
                if (!_loaded && m.isNotEmpty) {
                  _loaded = true;
                  _edu = m['educationLevel']?.toString() ?? 'Bachelor';
                  _dept.text = m['department']?.toString() ?? '';
                  _codes.text = asList(m['qualificationCodes']).join(', ');
                  _cities.text = asList(m['preferredCities']).join(', ');
                  final scores = asList(m['scores']);
                  if (scores.isNotEmpty) {
                    final first = asMap(scores.first);
                    _scoreType.text = first['scoreType']?.toString() ?? 'P3';
                    _scoreYear.text = '${first['examYear'] ?? DateTime.now().year}';
                    _scoreVal.text = '${first['score'] ?? ''}';
                  }
                }
                return Column(
                  crossAxisAlignment: CrossAxisAlignment.stretch,
                  children: [
                    DropdownButtonFormField<String>(
                      initialValue: _edu,
                      decoration: const InputDecoration(labelText: 'Öğrenim düzeyi'),
                      items: const [
                        DropdownMenuItem(value: 'Secondary', child: Text('Ortaöğretim')),
                        DropdownMenuItem(value: 'Associate', child: Text('Ön lisans')),
                        DropdownMenuItem(value: 'Bachelor', child: Text('Lisans')),
                        DropdownMenuItem(value: 'Graduate', child: Text('Lisansüstü')),
                      ],
                      onChanged: (v) => setState(() => _edu = v ?? 'Bachelor'),
                    ),
                    const SizedBox(height: 12),
                    TextField(controller: _dept, decoration: const InputDecoration(labelText: 'Mezuniyet bölümü')),
                    const SizedBox(height: 12),
                    TextField(controller: _codes, decoration: const InputDecoration(labelText: 'Nitelik kodları (virgülle)')),
                    const SizedBox(height: 12),
                    TextField(controller: _cities, decoration: const InputDecoration(labelText: 'Tercih edilen şehirler (virgülle)')),
                    const SizedBox(height: 12),
                    Row(
                      children: [
                        Expanded(child: TextField(controller: _scoreType, decoration: const InputDecoration(labelText: 'Puan türü'))),
                        const SizedBox(width: 8),
                        Expanded(child: TextField(controller: _scoreYear, keyboardType: TextInputType.number, decoration: const InputDecoration(labelText: 'Yıl'))),
                        const SizedBox(width: 8),
                        Expanded(child: TextField(controller: _scoreVal, keyboardType: TextInputType.number, decoration: const InputDecoration(labelText: 'Puan'))),
                      ],
                    ),
                    const SizedBox(height: 16),
                    FilledButton(onPressed: _saving ? null : _save, child: Text(_saving ? 'Kaydediliyor…' : 'KPSS profilini kaydet')),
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
