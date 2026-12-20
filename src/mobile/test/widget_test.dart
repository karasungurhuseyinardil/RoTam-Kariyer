import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:flutter_test/flutter_test.dart';
import 'package:rotam_mobile/core/api.dart';
import 'package:rotam_mobile/main.dart';

class _GuestSessionController extends SessionController {
  @override
  SessionPhase build() => SessionPhase.guest;
}

void main() {
  testWidgets('RoTamApp renders onboarding for guest session', (WidgetTester tester) async {
    await tester.pumpWidget(
      ProviderScope(
        overrides: [
          sessionProvider.overrideWith(_GuestSessionController.new),
        ],
        child: const RoTamApp(),
      ),
    );
    await tester.pumpAndSettle();

    expect(find.text('Kamu ve Özel Sektör Tek Yerde'), findsOneWidget);
    expect(find.text('Devam et'), findsOneWidget);
    expect(find.text('Hesap oluştur'), findsOneWidget);

    await tester.tap(find.text('Devam et'));
    await tester.pumpAndSettle();
    await tester.tap(find.text('Devam et'));
    await tester.pumpAndSettle();

    expect(find.text('Giriş yap'), findsOneWidget);
  });
}
