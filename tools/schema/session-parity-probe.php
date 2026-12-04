<?php
/**
 * Records how Laravel's MySQL connection behaves for the D28 session-parity cases (S-002, FR-008).
 *
 * Connects exactly like Ewan-Laravel's `mysql` connection: PDO default attributes from
 * Illuminate\Database\Connectors\Connector::$options, then `set names 'utf8' collate 'utf8_unicode_ci'`
 * (MySqlConnector::configureEncoding) and, because `strict => false`, `set session sql_mode='NO_ENGINE_SUBSTITUTION'`
 * (MySqlConnector::setModes). Values are read back server-side (CAST/HEX) so the client stack does not colour them.
 *
 * Usage: php session-parity-probe.php <host> <port> <database> <user> <password> <output.json>
 * Run only against a disposable database: it creates and drops the table `parity_probe`.
 */

[$script, $host, $port, $db, $user, $pass, $out] = $argv + array_fill(0, 7, null);
if ($out === null) {
    fwrite(STDERR, "usage: php session-parity-probe.php host port database user password output.json\n");
    exit(2);
}

$pdo = new PDO("mysql:host={$host};port={$port};dbname={$db}", $user, $pass, [
    PDO::ATTR_CASE => PDO::CASE_NATURAL,
    PDO::ATTR_ERRMODE => PDO::ERRMODE_EXCEPTION,
    PDO::ATTR_ORACLE_NULLS => PDO::NULL_NATURAL,
    PDO::ATTR_STRINGIFY_FETCHES => false,
    PDO::ATTR_EMULATE_PREPARES => false,
]);
$pdo->prepare("set names 'utf8' collate 'utf8_unicode_ci'")->execute();
$pdo->prepare("set session sql_mode='NO_ENGINE_SUBSTITUTION'")->execute();

$ddl = file_get_contents(__DIR__ . '/session-parity-table.sql');
$pdo->exec('DROP TABLE IF EXISTS parity_probe');
$pdo->exec($ddl);

$cases = json_decode(file_get_contents(__DIR__ . '/session-parity-cases.json'), true);
$results = [];
foreach ($cases as $case) {
    $id = $case['id'];
    $error = null;
    try {
        $pdo->exec('DELETE FROM parity_probe');
        foreach ($case['setup'] as $step) {
            $stmt = $pdo->prepare($step['sql']);
            $stmt->execute($step['params'] ?? []);
        }
        $value = $pdo->query($case['read'])->fetchColumn();
        $value = $value === false || $value === null ? null : (string) $value;
    } catch (Throwable $e) {
        $value = null;
        $error = get_class($e);
    }
    $results[$id] = ['value' => $value, 'error' => $error];
}
$pdo->exec('DROP TABLE IF EXISTS parity_probe');

$session = $pdo->query('SELECT @@session.sql_mode, @@character_set_connection, @@collation_connection')->fetch(PDO::FETCH_NUM);
$payload = [
    'recordedWith' => 'PHP ' . PHP_VERSION . ' / PDO mysql (Laravel mysql connection settings)',
    'server' => $pdo->query('SELECT @@version')->fetchColumn(),
    'session' => ['sql_mode' => $session[0], 'character_set_connection' => $session[1], 'collation_connection' => $session[2]],
    'cases' => $results,
];
file_put_contents($out, json_encode($payload, JSON_PRETTY_PRINT | JSON_UNESCAPED_UNICODE | JSON_UNESCAPED_SLASHES) . "\n");
echo "wrote {$out}\n";
