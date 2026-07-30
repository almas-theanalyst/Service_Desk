/// The capability names this app checks, mirroring `Common/Auth/Capabilities.cs`.
///
/// The client hides what the server would refuse; it does not enforce anything
/// (`SKILL.md` §6). Every screen guarded here has a `.RequireCapability` on the
/// endpoint behind it, and that is the one that matters.
abstract final class Capabilities {
  /// Read physical-verification cycles and captures.
  static const String verificationView = 'verification.view';

  /// Record a physical verification.
  static const String verificationRecord = 'verification.record';

  /// Read the asset register.
  static const String assetView = 'asset.view';
}

/// A signed-in user, as the API described them at sign-in.
///
/// Capabilities are resolved once, server-side, and travel in the token
/// (`ARCHITECTURE.md` §3.2) — so this is a snapshot, and a role change takes
/// effect at the next sign-in. That trade is deliberate on the server and the
/// client must not paper over it by guessing.
class Session {
  /// Creates a session.
  const Session({
    required this.token,
    required this.expiresOnUtc,
    required this.displayName,
    required this.roles,
    required this.capabilities,
    required this.branchIds,
    required this.hasAllBranches,
    required this.mustChangePassword,
  });

  /// Reads the `SignInResponse` shape returned by `/login` and `/mfa/verify`.
  factory Session.fromJson(Map<String, dynamic> json) => Session(
    token: json['token'] as String? ?? '',
    expiresOnUtc:
        DateTime.tryParse(json['expiresOnUtc'] as String? ?? '')?.toUtc() ??
        DateTime.fromMillisecondsSinceEpoch(0, isUtc: true),
    displayName: json['displayName'] as String? ?? '',
    roles: _stringList(json['roles']),
    capabilities: _stringList(json['capabilities']),
    branchIds: <int>[
      ...?(json['branchIds'] as List<dynamic>?)?.whereType<int>(),
    ],
    hasAllBranches: json['hasAllBranches'] as bool? ?? false,
    mustChangePassword: json['mustChangePassword'] as bool? ?? false,
  );

  /// Bearer token for every subsequent call.
  final String token;

  /// When the token stops being accepted.
  final DateTime expiresOnUtc;

  /// Shown in the app bar.
  final String displayName;

  /// Every role held.
  final List<String> roles;

  /// Effective capability set.
  final List<String> capabilities;

  /// Branches in reach; empty when [hasAllBranches] is true.
  final List<int> branchIds;

  /// True when reach is every branch, including ones opened later.
  final bool hasAllBranches;

  /// True when the user must change their password before doing anything else.
  final bool mustChangePassword;

  /// True once the token's own expiry has passed.
  ///
  /// Checked before restoring a stored session so the app opens on the sign-in
  /// screen rather than on a scan screen that will 401 at the first submit —
  /// which, offline, would be discovered hours later at sync time.
  bool get isExpired => DateTime.now().toUtc().isAfter(expiresOnUtc);

  /// True when the user holds [capability].
  bool can(String capability) => capabilities.contains(capability);

  /// Serializes for [TokenStore].
  Map<String, dynamic> toJson() => <String, dynamic>{
    'token': token,
    'expiresOnUtc': expiresOnUtc.toIso8601String(),
    'displayName': displayName,
    'roles': roles,
    'capabilities': capabilities,
    'branchIds': branchIds,
    'hasAllBranches': hasAllBranches,
    'mustChangePassword': mustChangePassword,
  };

  static List<String> _stringList(dynamic value) => <String>[
    ...?(value as List<dynamic>?)?.whereType<String>(),
  ];
}
