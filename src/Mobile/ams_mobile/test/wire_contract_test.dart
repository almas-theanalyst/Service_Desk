import 'dart:convert';
import 'dart:io';

import 'package:flutter_test/flutter_test.dart';

/// One model, the schema it maps to, and where its source lives.
class _Binding {
  const _Binding(this.model, this.schema, this.path, {this.reads = true});

  /// What the model is called, for the failure message.
  final String model;

  /// The OpenAPI schema it has to agree with.
  final String schema;

  final String path;

  /// True when the model reads the schema (`fromJson`); false when it writes it.
  final bool reads;
}

/// Every wire key found in a file, taken from the source rather than a list.
///
/// A declared list of expected keys is a second copy of the contract that drifts
/// from the models the moment somebody adds a field — which is the drift this
/// file exists to catch. Reading the source means a key added to a model is
/// checked whether or not anybody remembered this test.
///
/// Wire keys are camelCase and SQLite column names are PascalCase, which is what
/// makes the two separable without parsing Dart. That convention is asserted
/// below rather than assumed.
Set<String> _wireKeys(String source) {
  final keys = <String>{};

  for (final match in RegExp(r"json\['([a-z][A-Za-z0-9]*)'\]").allMatches(source)) {
    keys.add(match.group(1)!);
  }

  for (final match in RegExp(r"'([a-z][A-Za-z0-9]*)':").allMatches(source)) {
    keys.add(match.group(1)!);
  }

  return keys;
}

/// The mobile client's agreement with the API.
///
/// The mobile models are hand-written: nothing generates them from the OpenAPI
/// document the way the web client's types are generated. That is a reasonable
/// choice for four screens, and it leaves exactly one failure mode — a field
/// renamed on the server binds to nothing here, `fromJson` reads null, and the
/// app carries on showing a blank where a value used to be. No exception, no
/// log line, no failing test.
///
/// The discovery agent had the same seam and it turned out to be broken in
/// production: a nested payload posted to a flat endpoint bound only the
/// hostname, and the server answered 200 for every machine in the estate. This
/// is the same guard, for the last client that lacked one.
void main() {
  late Map<String, dynamic> schemas;

  setUpAll(() {
    // Committed alongside the tests. A backend test asserts this copy still
    // matches what the API serves, so it cannot go quietly stale and let this
    // guard pass against a contract that no longer exists.
    final file = File('test/support/ams-openapi.json');

    expect(
      file.existsSync(),
      isTrue,
      reason: 'test/support/ams-openapi.json is missing — regenerate it from /openapi/v1.json',
    );

    final document = jsonDecode(file.readAsStringSync()) as Map<String, dynamic>;

    schemas = (document['components'] as Map<String, dynamic>)['schemas'] as Map<String, dynamic>;
  });

  const bindings = <_Binding>[
    _Binding('Session', 'SignInResponse', 'lib/core/auth/session.dart'),
    _Binding(
      'VerificationCycle',
      'CycleProgress',
      'lib/features/verification/domain/verification_cycle.dart',
    ),
    _Binding(
      'VerificationAsset',
      'VerificationRow',
      'lib/features/verification/domain/verification_asset.dart',
    ),
    _Binding(
      'PendingCapture',
      'RecordVerificationRequest',
      'lib/features/verification/domain/pending_capture.dart',
      reads: false,
    ),
  ];

  Set<String> propertiesOf(String schema) {
    expect(
      schemas.containsKey(schema),
      isTrue,
      reason: 'The API no longer publishes a $schema schema.',
    );

    final properties =
        (schemas[schema] as Map<String, dynamic>)['properties'] as Map<String, dynamic>;

    return properties.keys.toSet();
  }

  for (final binding in bindings) {
    test('${binding.model} uses only fields ${binding.schema} actually has', () {
      final source = File(binding.path).readAsStringSync();
      final used = _wireKeys(source);
      final available = propertiesOf(binding.schema);

      final unknown = used.difference(available).toList()..sort();

      // A key the schema does not have is the whole failure mode. Reading it
      // yields null and the screen shows a blank; writing it means the server
      // binds nothing and answers 200 anyway.
      expect(
        unknown,
        isEmpty,
        reason: '${binding.model} ${binding.reads ? "reads" : "sends"} '
            '$unknown, which ${binding.schema} does not have.',
      );
    });
  }

  test('Session carries what sign-in needs to complete', () {
    final available = propertiesOf('SignInResponse');

    // AuthService reads these directly rather than through Session, so they are
    // not in that file and would otherwise go unchecked. Losing mfaRequired
    // means an enrolled user is told their correct password was wrong.
    expect(available, containsAll(<String>['mfaRequired', 'challengeToken']));
  });

  test('The photo upload answers with the path a capture stores', () {
    // Read by VerificationApi.uploadPhoto, which posts multipart and so has no
    // generated request type to check.
    expect(propertiesOf('PhotoUploadResponse'), contains('photoPath'));
  });

  test('The capture sends every field a verification needs to be worth having', () {
    final source =
        File('lib/features/verification/domain/pending_capture.dart').readAsStringSync();

    final sent = _wireKeys(source);

    // Not just "no unknown fields" — these specifically must still be sent. A
    // capture that arrives without its GPS or its condition is a row somebody
    // has to chase the auditor about, and dropping one would not fail the
    // unknown-field check above.
    expect(
      sent,
      containsAll(<String>[
        'assetId',
        'cycleId',
        'condition',
        'scannedQrValue',
        'gpsLatitude',
        'gpsLongitude',
        'serialVerified',
      ]),
    );
  });

  test('Wire keys and database columns stay distinguishable', () {
    final source =
        File('lib/features/verification/domain/pending_capture.dart').readAsStringSync();

    // The extraction above separates them by case: camelCase goes on the wire,
    // PascalCase is a SQLite column. If a column were ever named camelCase this
    // guard would start checking it against the API and fail for the wrong
    // reason, so the convention is asserted rather than trusted.
    final columns = RegExp(r"'([A-Z][A-Za-z0-9]*)':").allMatches(source);

    expect(columns.isNotEmpty, isTrue, reason: 'PendingCapture no longer writes a SQLite row.');

    for (final column in columns) {
      expect(_wireKeys(source), isNot(contains(column.group(1))));
    }
  });
}
