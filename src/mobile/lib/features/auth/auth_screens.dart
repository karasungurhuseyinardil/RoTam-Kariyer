import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';
import 'package:go_router/go_router.dart';
import 'package:url_launcher/url_launcher.dart';
import '../../core/api.dart';
import '../../core/theme.dart';
import '../../core/widgets.dart';

const _siteUrl = String.fromEnvironment('SITE_URL', defaultValue: 'https://rotam-web.onrender.com');
Future<void> _openPage(String path) => launchUrl(Uri.parse('$_siteUrl/$path'), mode: LaunchMode.externalApplication);

class SplashScreen extends StatelessWidget {
  const SplashScreen({super.key});
  @override
  Widget build(BuildContext context) {
    return Scaffold(
      backgroundColor: RoTamTheme.navy,
      body: Center(
        child: Column(
          mainAxisSize: MainAxisSize.min,
          children: [
            Container(
              width: 72,
              height: 72,
              decoration: BoxDecoration(color: RoTamTheme.blue, borderRadius: BorderRadius.circular(20)),
              child: const Icon(Icons.explore_rounded, color: Colors.white, size: 40),
            ),
            const SizedBox(height: 16),
            const Text('RoTam Kariyer', style: TextStyle(color: Colors.white, fontSize: 24, fontWeight: FontWeight.bold)),
            const SizedBox(height: 8),
            const Text('Kariyerinin rotasını birlikte çizelim.', style: TextStyle(color: Color(0xFFB6C7E3))),
            const SizedBox(height: 24),
            const CircularProgressIndicator(color: Colors.white),
          ],
        ),
      ),
    );
  }
}

class OnboardingScreen extends StatefulWidget {
  const OnboardingScreen({super.key});
  @override
  State<OnboardingScreen> createState() => _OnboardingScreenState();
}

class _OnboardingScreenState extends State<OnboardingScreen> {
  final _controller = PageController();
  int _page = 0;

  static const _slides = [
    (
      icon: Icons.work_outline_rounded,
      title: 'Kamu ve Özel Sektör Tek Yerde',
      body: 'KPSS merkezi atamaları, kurum duyuruları ve özel sektör iş ilanlarını kaynaklarıyla keşfet.',
    ),
    (
      icon: Icons.school_outlined,
      title: 'KPSS Uygunluk Analizi',
      body: 'Öğrenim düzeyi, nitelik kodları ve puan bilgilerinle kadro koşullarını adım adım kontrol et.',
    ),
    (
      icon: Icons.auto_awesome_outlined,
      title: 'RoTam AI Kariyer Asistanı',
      body: 'Profiline özel hibrit iş eşleştirmeleri ve yapay zekâ destekli kariyer önerileri al.',
    ),
  ];

  @override
  void dispose() {
    _controller.dispose();
    super.dispose();
  }

  @override
  Widget build(BuildContext context) {
    return Scaffold(
      body: SafeArea(
        child: Padding(
          padding: const EdgeInsets.all(24),
          child: Column(
            children: [
              Align(
                alignment: Alignment.centerRight,
                child: TextButton(onPressed: () => context.go('/giris'), child: const Text('Atla')),
              ),
              Expanded(
                child: PageView.builder(
                  controller: _controller,
                  itemCount: _slides.length,
                  onPageChanged: (i) => setState(() => _page = i),
                  itemBuilder: (_, i) {
                    final s = _slides[i];
                    return Column(
                      mainAxisAlignment: MainAxisAlignment.center,
                      children: [
                        CircleAvatar(
                          radius: 44,
                          backgroundColor: const Color(0xFFEAF1FF),
                          child: Icon(s.icon, size: 42, color: RoTamTheme.blue),
                        ),
                        const SizedBox(height: 28),
                        Text(s.title, textAlign: TextAlign.center, style: Theme.of(context).textTheme.headlineSmall?.copyWith(fontWeight: FontWeight.bold, color: RoTamTheme.navy)),
                        const SizedBox(height: 12),
                        Text(s.body, textAlign: TextAlign.center, style: Theme.of(context).textTheme.bodyLarge?.copyWith(color: const Color(0xFF5A6B82))),
                      ],
                    );
                  },
                ),
              ),
              Row(
                mainAxisAlignment: MainAxisAlignment.center,
                children: List.generate(_slides.length, (i) => Container(
                  margin: const EdgeInsets.symmetric(horizontal: 4),
                  width: _page == i ? 20 : 8,
                  height: 8,
                  decoration: BoxDecoration(
                    color: _page == i ? RoTamTheme.blue : const Color(0xFFD2DCEC),
                    borderRadius: BorderRadius.circular(8),
                  ),
                )),
              ),
              const SizedBox(height: 24),
              SizedBox(
                width: double.infinity,
                child: FilledButton(
                  onPressed: () {
                    if (_page < _slides.length - 1) {
                      _controller.nextPage(duration: const Duration(milliseconds: 250), curve: Curves.easeOut);
                    } else {
                      context.go('/giris');
                    }
                  },
                  child: Text(_page < _slides.length - 1 ? 'Devam et' : 'Giriş yap'),
                ),
              ),
              const SizedBox(height: 8),
              SizedBox(
                width: double.infinity,
                child: OutlinedButton(onPressed: () => context.go('/kayit'), child: const Text('Hesap oluştur')),
              ),
            ],
          ),
        ),
      ),
    );
  }
}

class LoginScreen extends ConsumerStatefulWidget {
  const LoginScreen({super.key});
  @override
  ConsumerState<LoginScreen> createState() => _LoginScreenState();
}

class _LoginScreenState extends ConsumerState<LoginScreen> {
  final _formKey = GlobalKey<FormState>();
  final _email = TextEditingController();
  final _password = TextEditingController();
  bool _busy = false;

  @override
  void dispose() {
    _email.dispose();
    _password.dispose();
    super.dispose();
  }

  Future<void> _submit() async {
    if (!_formKey.currentState!.validate()) return;
    setState(() => _busy = true);
    try {
      await ref.read(sessionProvider.notifier).login(_email.text.trim(), _password.text);
      if (mounted) context.go('/panel');
    } catch (e) {
      if (mounted) showError(context, e);
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  @override
  Widget build(BuildContext context) {
    return PageFrame(
      title: 'Giriş yap',
      subtitle: 'Kariyer çalışma alanına erişmek için giriş yap.',
      children: [
        Form(
          key: _formKey,
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.stretch,
            children: [
              TextFormField(
                controller: _email,
                keyboardType: TextInputType.emailAddress,
                decoration: const InputDecoration(labelText: 'E-posta adresi'),
                validator: (v) => (v == null || !v.contains('@')) ? 'Geçerli bir e-posta girin.' : null,
              ),
              const SizedBox(height: 14),
              TextFormField(
                controller: _password,
                obscureText: true,
                decoration: const InputDecoration(labelText: 'Parola'),
                validator: (v) => (v == null || v.length < 12) ? 'Parola en az 12 karakter olmalıdır.' : null,
              ),
              const SizedBox(height: 8),
              Align(
                alignment: Alignment.centerRight,
                child: TextButton(onPressed: () => context.push('/sifremi-unuttum'), child: const Text('Parolamı unuttum')),
              ),
              const SizedBox(height: 12),
              FilledButton(
                onPressed: _busy ? null : _submit,
                child: Text(_busy ? 'Giriş yapılıyor…' : 'Giriş yap'),
              ),
              const SizedBox(height: 12),
              TextButton(onPressed: () => context.go('/kayit'), child: const Text('Hesabın yok mu? Hesap oluştur')),
            ],
          ),
        ),
      ],
    );
  }
}

class RegisterScreen extends ConsumerStatefulWidget {
  const RegisterScreen({super.key});
  @override
  ConsumerState<RegisterScreen> createState() => _RegisterScreenState();
}

class _RegisterScreenState extends ConsumerState<RegisterScreen> {
  final _formKey = GlobalKey<FormState>();
  final _email = TextEditingController();
  final _password = TextEditingController();
  bool _busy = false;
  bool _sent = false;

  @override
  void dispose() {
    _email.dispose();
    _password.dispose();
    super.dispose();
  }

  Future<void> _submit() async {
    if (!_formKey.currentState!.validate()) return;
    setState(() => _busy = true);
    try {
      await ref.read(apiProvider).request('POST', '/auth/register', data: {
        'email': _email.text.trim(),
        'password': _password.text,
      });
      if (mounted) setState(() => _sent = true);
    } catch (e) {
      if (mounted) showError(context, e);
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  @override
  Widget build(BuildContext context) {
    return PageFrame(
      title: 'Hesap oluştur',
      subtitle: 'E-posta doğrulamasıyla güvenli RoTam Kariyer hesabını aç.',
      children: _sent
          ? [
              InfoCard(
                title: 'Doğrulama bağlantısı gönderildi',
                text: 'E-posta adresindeki bağlantıyı onayladıktan sonra giriş yapabilirsin.',
                child: FilledButton(onPressed: () => context.go('/giris'), child: const Text('Giriş ekranına git')),
              ),
            ]
          : [
              Form(
                key: _formKey,
                child: Column(
                  crossAxisAlignment: CrossAxisAlignment.stretch,
                  children: [
                    TextFormField(
                      controller: _email,
                      keyboardType: TextInputType.emailAddress,
                      decoration: const InputDecoration(labelText: 'E-posta adresi'),
                      validator: (v) => (v == null || !v.contains('@')) ? 'Geçerli bir e-posta girin.' : null,
                    ),
                    const SizedBox(height: 14),
                    TextFormField(
                      controller: _password,
                      obscureText: true,
                      decoration: const InputDecoration(
                        labelText: 'Parola',
                        helperText: 'En az 12 karakter, büyük/küçük harf, rakam ve özel karakter.',
                      ),
                      validator: (v) => (v == null || v.length < 12) ? 'Parola en az 12 karakter olmalıdır.' : null,
                    ),
                    const SizedBox(height: 20),
                    const Text(
                      'Hesap oluşturarak Kullanım koşullarını kabul edersin. Verilerinin nasıl işlendiği KVKK aydınlatma metninde yazar.',
                    ),
                    Wrap(
                      children: [
                        TextButton(onPressed: () => _openPage('kullanim-kosullari'), child: const Text('Kullanım koşulları')),
                        TextButton(onPressed: () => _openPage('kvkk'), child: const Text('KVKK aydınlatma metni')),
                      ],
                    ),
                    const SizedBox(height: 12),
                    FilledButton(
                      onPressed: _busy ? null : _submit,
                      child: Text(_busy ? 'Kaydediliyor…' : 'Hesap oluştur'),
                    ),
                    const SizedBox(height: 12),
                    TextButton(onPressed: () => context.go('/giris'), child: const Text('Zaten hesabın var mı? Giriş yap')),
                  ],
                ),
              ),
            ],
    );
  }
}

class ForgotPasswordScreen extends ConsumerStatefulWidget {
  const ForgotPasswordScreen({super.key});
  @override
  ConsumerState<ForgotPasswordScreen> createState() => _ForgotPasswordScreenState();
}

class _ForgotPasswordScreenState extends ConsumerState<ForgotPasswordScreen> {
  final _email = TextEditingController();
  bool _busy = false;
  bool _sent = false;

  @override
  void dispose() {
    _email.dispose();
    super.dispose();
  }

  Future<void> _submit() async {
    if (!_email.text.contains('@')) return;
    setState(() => _busy = true);
    try {
      await ref.read(apiProvider).request('POST', '/auth/forgot-password', data: {'email': _email.text.trim()});
      if (mounted) setState(() => _sent = true);
    } catch (e) {
      if (mounted) showError(context, e);
    } finally {
      if (mounted) setState(() => _busy = false);
    }
  }

  @override
  Widget build(BuildContext context) {
    return PageFrame(
      title: 'Parola sıfırlama',
      subtitle: 'Kayıtlı e-posta adresine sıfırlama bağlantısı gönderilir.',
      children: [
        if (_sent)
          const InfoCard(
            title: 'İstek alındı',
            text: 'E-posta adresin sistemde kayıtlıysa parola sıfırlama bağlantısı gönderildi.',
          )
        else ...[
          TextField(controller: _email, keyboardType: TextInputType.emailAddress, decoration: const InputDecoration(labelText: 'E-posta adresi')),
          const SizedBox(height: 16),
          FilledButton(onPressed: _busy ? null : _submit, child: Text(_busy ? 'Gönderiliyor…' : 'Bağlantı gönder')),
        ],
      ],
    );
  }
}
