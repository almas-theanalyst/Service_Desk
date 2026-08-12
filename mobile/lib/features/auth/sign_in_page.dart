import 'package:flutter/material.dart';
import 'package:flutter_riverpod/flutter_riverpod.dart';

import '../../core/auth/auth_controller.dart';

/// Sign in. Two steps, because the API has two: an enrolled user gets a
/// challenge token and no access token, and is not signed in until the code is
/// verified.
class SignInPage extends ConsumerStatefulWidget {
  const SignInPage({super.key});

  @override
  ConsumerState<SignInPage> createState() => _SignInPageState();
}

class _SignInPageState extends ConsumerState<SignInPage> {
  final _username = TextEditingController();
  final _password = TextEditingController();
  final _code = TextEditingController();
  final _formKey = GlobalKey<FormState>();
  bool _obscure = true;

  @override
  void dispose() {
    _username.dispose();
    _password.dispose();
    _code.dispose();
    super.dispose();
  }

  Future<void> _submitCredentials() async {
    if (!(_formKey.currentState?.validate() ?? false)) {
      return;
    }
    await ref
        .read(authControllerProvider.notifier)
        .signIn(username: _username.text, password: _password.text);
    _password.clear();
  }

  Future<void> _submitCode() async {
    if (_code.text.trim().isEmpty) {
      return;
    }
    await ref.read(authControllerProvider.notifier).verifyMfaCode(_code.text);
  }

  @override
  Widget build(BuildContext context) {
    final state = ref.watch(authControllerProvider);
    final theme = Theme.of(context);
    final isMfa = state.stage == SignInStage.mfa;

    return Scaffold(
      body: SafeArea(
        child: Center(
          child: SingleChildScrollView(
            // The keyboard covers half a handset. Without this the password
            // field is behind it and the button is off-screen.
            padding: const EdgeInsets.symmetric(horizontal: 24, vertical: 32),
            child: ConstrainedBox(
              constraints: const BoxConstraints(maxWidth: 420),
              child: Form(
                key: _formKey,
                child: Column(
                  crossAxisAlignment: CrossAxisAlignment.stretch,
                  children: [
                    Image.asset('assets/images/fujitec-logo.png', width: 160),
                    const SizedBox(height: 40),
                    Text(
                      isMfa ? 'Two-factor code' : 'Sign in',
                      style: theme.textTheme.headlineSmall?.copyWith(fontWeight: FontWeight.w700),
                    ),
                    const SizedBox(height: 6),
                    Text(
                      isMfa
                          ? 'Enter the code from your authenticator app, or a recovery code.'
                          : 'Use your AMS account to record verifications.',
                      style: theme.textTheme.bodyMedium?.copyWith(
                        color: theme.colorScheme.onSurfaceVariant,
                      ),
                    ),
                    const SizedBox(height: 28),
                    if (isMfa) ..._mfaFields() else ..._credentialFields(),
                    if (state.error case final String message) ...[
                      const SizedBox(height: 16),
                      _ErrorBox(message: message),
                    ],
                    const SizedBox(height: 24),
                    FilledButton(
                      onPressed: state.busy ? null : (isMfa ? _submitCode : _submitCredentials),
                      style: FilledButton.styleFrom(
                        minimumSize: const Size.fromHeight(52),
                        shape: RoundedRectangleBorder(
                          borderRadius: BorderRadius.circular(12),
                        ),
                      ),
                      child: state.busy
                          ? const SizedBox(
                              width: 20,
                              height: 20,
                              child: CircularProgressIndicator(strokeWidth: 2),
                            )
                          : Text(isMfa ? 'Verify' : 'Sign in'),
                    ),
                    if (isMfa) ...[
                      const SizedBox(height: 8),
                      TextButton(
                        onPressed: state.busy
                            ? null
                            : () {
                                _code.clear();
                                ref.read(authControllerProvider.notifier).cancelMfa();
                              },
                        child: const Text('Use a different account'),
                      ),
                    ],
                  ],
                ),
              ),
            ),
          ),
        ),
      ),
    );
  }

  List<Widget> _credentialFields() => [
    TextFormField(
      controller: _username,
      autofillHints: const [AutofillHints.username],
      textInputAction: TextInputAction.next,
      maxLength: 100,
      decoration: _decoration('Username', Icons.person_outline),
      validator: (value) =>
          (value == null || value.trim().isEmpty) ? 'Enter your username' : null,
    ),
    const SizedBox(height: 16),
    TextFormField(
      controller: _password,
      autofillHints: const [AutofillHints.password],
      obscureText: _obscure,
      maxLength: 256,
      onFieldSubmitted: (_) => _submitCredentials(),
      decoration: _decoration('Password', Icons.lock_outline).copyWith(
        suffixIcon: IconButton(
          icon: Icon(_obscure ? Icons.visibility_outlined : Icons.visibility_off_outlined),
          tooltip: _obscure ? 'Show password' : 'Hide password',
          onPressed: () => setState(() => _obscure = !_obscure),
        ),
      ),
      validator: (value) => (value == null || value.isEmpty) ? 'Enter your password' : null,
    ),
  ];

  List<Widget> _mfaFields() => [
    TextFormField(
      controller: _code,
      autofillHints: const [AutofillHints.oneTimeCode],
      keyboardType: TextInputType.text,
      textAlign: TextAlign.center,
      style: const TextStyle(fontSize: 22, letterSpacing: 6, fontWeight: FontWeight.w600),
      onFieldSubmitted: (_) => _submitCode(),
      decoration: _decoration('Code', Icons.shield_outlined).copyWith(hintText: '000000'),
    ),
  ];

  InputDecoration _decoration(String label, IconData icon) => InputDecoration(
    labelText: label,
    prefixIcon: Icon(icon),
    counterText: '',
    filled: true,
    border: OutlineInputBorder(
      borderRadius: BorderRadius.circular(12),
      borderSide: BorderSide.none,
    ),
  );
}

class _ErrorBox extends StatelessWidget {
  const _ErrorBox({required this.message});

  final String message;

  @override
  Widget build(BuildContext context) {
    final scheme = Theme.of(context).colorScheme;

    return Container(
      padding: const EdgeInsets.symmetric(horizontal: 12, vertical: 10),
      decoration: BoxDecoration(
        color: scheme.errorContainer,
        borderRadius: BorderRadius.circular(12),
      ),
      child: Row(
        children: [
          Icon(Icons.error_outline, size: 18, color: scheme.onErrorContainer),
          const SizedBox(width: 8),
          Expanded(
            child: Text(
              message,
              style: TextStyle(color: scheme.onErrorContainer, fontSize: 13),
            ),
          ),
        ],
      ),
    );
  }
}
