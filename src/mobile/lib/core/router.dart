import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import '../features/ai/ai_screen.dart';
import '../features/auth/auth_screens.dart';
import '../features/dashboard/dashboard_screen.dart';
import '../features/jobs/jobs_screens.dart';
import '../features/kpss/kpss_screen.dart';
import '../features/profile/profile_and_billing_screens.dart';
import 'api.dart';
import 'navigation_key.dart';

final routerProvider = Provider<GoRouter>((ref) {
  final phase = ref.watch(sessionProvider);
  return GoRouter(
    navigatorKey: rootNavigatorKey,
    initialLocation: '/splash',
    redirect: (context, state) {
      final loc = state.matchedLocation;
      final isPublic = loc == '/onboarding' || loc == '/giris' || loc == '/kayit' || loc == '/sifremi-unuttum';
      if (phase == SessionPhase.loading) return loc == '/splash' ? null : '/splash';
      if (phase == SessionPhase.guest) return isPublic ? null : '/onboarding';
      if (phase == SessionPhase.member && (loc == '/splash' || isPublic)) return '/panel';
      return null;
    },
    routes: [
      GoRoute(path: '/splash', builder: (_, _) => const SplashScreen()),
      GoRoute(path: '/onboarding', builder: (_, _) => const OnboardingScreen()),
      GoRoute(path: '/giris', builder: (_, _) => const LoginScreen()),
      GoRoute(path: '/kayit', builder: (_, _) => const RegisterScreen()),
      GoRoute(path: '/sifremi-unuttum', builder: (_, _) => const ForgotPasswordScreen()),
      ShellRoute(
        builder: (context, state, child) {
          final loc = state.matchedLocation;
          final idx = loc.startsWith('/ilanlar')
              ? 1
              : loc.startsWith('/kpss')
                  ? 2
                  : loc.startsWith('/ai')
                      ? 3
                      : loc.startsWith('/profil')
                          ? 4
                          : 0;
          return MemberShell(index: idx, child: child);
        },
        routes: [
          GoRoute(path: '/panel', builder: (_, _) => const DashboardScreen()),
          GoRoute(path: '/ilanlar', builder: (_, _) => const JobDiscoverScreen()),
          GoRoute(path: '/kpss', builder: (_, _) => const KpssScreen()),
          GoRoute(path: '/ai', builder: (_, _) => const AiChatScreen()),
          GoRoute(path: '/profil', builder: (_, _) => const ProfileScreen()),
        ],
      ),
      GoRoute(
        path: '/ilanlar/:kind/:id',
        builder: (_, state) => JobDetailScreen(
          kind: state.pathParameters['kind'] ?? 'ozel',
          id: state.pathParameters['id'] ?? '',
        ),
      ),
      GoRoute(path: '/kayitli-ilanlar', builder: (_, _) => const SavedJobsScreen()),
      GoRoute(path: '/basvurular', builder: (_, _) => const ApplicationsScreen()),
      GoRoute(path: '/bildirimler', builder: (_, _) => const NotificationsScreen()),
      GoRoute(path: '/abonelik', builder: (_, _) => const SubscriptionPaywallScreen()),
    ],
  );
});
