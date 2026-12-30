import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import '../../core/theme.dart';
import '../../core/widgets.dart';

class MemberShell extends StatelessWidget {
  final Widget child;
  final int index;
  const MemberShell({super.key, required this.child, required this.index});

  @override
  Widget build(BuildContext context) {
    return Scaffold(
      body: child,
      bottomNavigationBar: NavigationBar(
        selectedIndex: index,
        onDestinationSelected: (i) {
          switch (i) {
            case 0:
              context.go('/panel');
            case 1:
              context.go('/ilanlar');
            case 2:
              context.go('/kpss');
            case 3:
              context.go('/ai');
            case 4:
              context.go('/profil');
          }
        },
        destinations: const [
          NavigationDestination(icon: Icon(Icons.dashboard_outlined), selectedIcon: Icon(Icons.dashboard), label: 'Panel'),
          NavigationDestination(icon: Icon(Icons.work_outline), selectedIcon: Icon(Icons.work), label: 'İlanlar'),
          NavigationDestination(icon: Icon(Icons.school_outlined), selectedIcon: Icon(Icons.school), label: 'KPSS'),
          NavigationDestination(icon: Icon(Icons.auto_awesome_outlined), selectedIcon: Icon(Icons.auto_awesome), label: 'RoTam AI'),
          NavigationDestination(icon: Icon(Icons.person_outline), selectedIcon: Icon(Icons.person), label: 'Profil'),
        ],
      ),
    );
  }
}

class DashboardScreen extends ConsumerWidget {
  const DashboardScreen({super.key});

  @override
  Widget build(BuildContext context, WidgetRef ref) {
    return Scaffold(
      appBar: AppBar(
        title: const Text('RoTam Kariyer'),
        actions: [
          IconButton(icon: const Icon(Icons.notifications_none_rounded), onPressed: () => context.push('/bildirimler')),
        ],
      ),
      body: SafeArea(
        child: ListView(
          padding: const EdgeInsets.all(16),
          children: [
            DataView(
              path: '/me/account',
              builder: (context, raw) {
                final data = asMap(raw);
                final plan = asMap(data['activePlan']);
                return Column(
                  crossAxisAlignment: CrossAxisAlignment.stretch,
                  children: [
                    Card(
                      color: RoTamTheme.navy,
                      child: Padding(
                        padding: const EdgeInsets.all(18),
                        child: Column(
                          crossAxisAlignment: CrossAxisAlignment.start,
                          children: [
                            const Text('Kariyer pusulan hazır', style: TextStyle(color: Colors.white, fontSize: 18, fontWeight: FontWeight.bold)),
                            const SizedBox(height: 6),
                            Text(
                              plan.isNotEmpty
                                  ? 'Aktif üyelik: ${plan['name'] ?? 'Üyelik'} · Bitiş ${dateText(plan['endDate'])}'
                                  : data['freeMembership'] == true
                                      ? 'Ücretsiz üyesin. İlanlar ve kişisel araçlar açık.'
                                      : 'Aktif üyeliğin bulunmuyor.',
                              style: const TextStyle(color: Color(0xFFC5D5EE)),
                            ),
                            const SizedBox(height: 12),
                            FilledButton.tonal(
                              onPressed: () => context.push('/abonelik'),
                              child: const Text('Üyeliğimi gör'),
                            ),
                          ],
                        ),
                      ),
                    ),
                    const SizedBox(height: 14),
                    Row(
                      children: [
                        Expanded(
                          child: _QuickTile(
                            icon: Icons.bookmark_outline,
                            label: 'Kayıtlı ilanlar',
                            onTap: () => context.push('/kayitli-ilanlar'),
                          ),
                        ),
                        const SizedBox(width: 12),
                        Expanded(
                          child: _QuickTile(
                            icon: Icons.assignment_outlined,
                            label: 'Başvurularım',
                            onTap: () => context.push('/basvurular'),
                          ),
                        ),
                      ],
                    ),
                    const SizedBox(height: 12),
                    Row(
                      children: [
                        Expanded(
                          child: _QuickTile(
                            icon: Icons.work_outline,
                            label: 'İlan keşfi',
                            onTap: () => context.go('/ilanlar'),
                          ),
                        ),
                        const SizedBox(width: 12),
                        Expanded(
                          child: _QuickTile(
                            icon: Icons.auto_awesome_outlined,
                            label: 'RoTam AI',
                            onTap: () => context.go('/ai'),
                          ),
                        ),
                      ],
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

class _QuickTile extends StatelessWidget {
  final IconData icon;
  final String label;
  final VoidCallback onTap;
  const _QuickTile({required this.icon, required this.label, required this.onTap});
  @override
  Widget build(BuildContext context) {
    return InkWell(
      borderRadius: BorderRadius.circular(18),
      onTap: onTap,
      child: Card(
        child: Padding(
          padding: const EdgeInsets.all(16),
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.start,
            children: [
              Icon(icon, color: RoTamTheme.blue),
              const SizedBox(height: 10),
              Text(label, style: const TextStyle(fontWeight: FontWeight.w600)),
            ],
          ),
        ),
      ),
    );
  }
}
