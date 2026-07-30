import 'package:flutter/material.dart';
import 'package:flutter/services.dart';
import 'package:provider/provider.dart';

import '../../../core/auth/auth_service.dart';
import '../../../shared/theme/app_theme.dart';
import '../../../shared/widgets/error_notice.dart';

/// The second sign-in step: an authenticator code or a recovery code.
///
/// Reached only when `/api/identity/login` answers with `mfaRequired: true`. The
/// challenge token it carries has its own audience, `ams-mfa-challenge`, is good
/// for five minutes and works at exactly one endpoint (`ARCHITECTURE.md` §4). It
/// lives in this screen's state and is never written to disk.
class MfaChallengeScreen extends StatefulWidget {
  /// Creates the screen for [challengeToken].
  const MfaChallengeScreen({required this.challengeToken, super.key});

  /// The short-lived token issued after the password was accepted.
  final String challengeToken;

  @override
  State<MfaChallengeScreen> createState() => _MfaChallengeScreenState();
}

class _MfaChallengeScreenState extends State<MfaChallengeScreen> {
  final TextEditingController _code = TextEditingController();

  bool _busy = false;
  String? _error;

  @override
  void dispose() {
    _code.dispose();
    super.dispose();
  }

  Future<void> _submit() async {
    final String code = _code.text.trim();

    if (code.isEmpty) {
      setState(() => _error = 'Enter the code from your authenticator app.');
      return;
    }

    setState(() {
      _busy = true;
      _error = null;
    });

    final NavigatorState navigator = Navigator.of(context);
    final SignInOutcome outcome = await context.read<AuthService>().verifyMfa(
      widget.challengeToken,
      code,
    );

    if (!mounted) {
      return;
    }

    setState(() => _busy = false);

    switch (outcome) {
      case SignedIn():
        // The root widget reacts to the session; this screen just steps aside.
        navigator.pop();
      case MfaRequired():
        setState(() => _error = 'That sign-in attempt has expired. Start again.');
      case SignInFailed(:final String message):
        setState(() {
          _error = message;
          _code.clear();
        });
    }
  }

  @override
  Widget build(BuildContext context) => Scaffold(
    appBar: AppBar(title: const Text('Two-step verification')),
    body: SafeArea(
      child: SingleChildScrollView(
        padding: const EdgeInsets.all(24),
        child: ConstrainedBox(
          constraints: const BoxConstraints(maxWidth: 420),
          child: Column(
            crossAxisAlignment: CrossAxisAlignment.stretch,
            children: <Widget>[
              Text(
                'Enter your code',
                style: Theme.of(
                  context,
                ).textTheme.titleLarge?.copyWith(fontWeight: FontWeight.w700),
              ),
              const SizedBox(height: 8),
              Text(
                'Open your authenticator app and enter the six-digit code. '
                'A recovery code works here too — each one can be used once.',
                style: Theme.of(
                  context,
                ).textTheme.bodyMedium?.copyWith(color: AppColors.muted),
              ),
              const SizedBox(height: 24),
              TextField(
                controller: _code,
                autofocus: true,
                keyboardType: TextInputType.visiblePassword,
                textInputAction: TextInputAction.done,
                autofillHints: const <String>[AutofillHints.oneTimeCode],
                // No digits-only filter: a recovery code is not six digits, and
                // silently stripping its characters would reject a valid code at
                // the one moment the user has nothing else to sign in with.
                inputFormatters: <TextInputFormatter>[
                  LengthLimitingTextInputFormatter(32),
                ],
                style: AppTheme.mono(size: 22, weight: FontWeight.w600),
                decoration: const InputDecoration(
                  labelText: 'Authenticator or recovery code',
                ),
                onSubmitted: (_) => _busy ? null : _submit(),
              ),
              if (_error != null) ...<Widget>[
                const SizedBox(height: 16),
                ErrorNotice(_error!),
              ],
              const SizedBox(height: 24),
              FilledButton(
                onPressed: _busy ? null : _submit,
                child: _busy
                    ? const SizedBox(
                        height: 20,
                        width: 20,
                        child: CircularProgressIndicator(
                          strokeWidth: 2,
                          color: Colors.white,
                        ),
                      )
                    : const Text('Verify'),
              ),
              const SizedBox(height: 12),
              TextButton(
                onPressed: _busy ? null : () => Navigator.of(context).pop(),
                child: const Text('Back to sign in'),
              ),
            ],
          ),
        ),
      ),
    ),
  );
}
