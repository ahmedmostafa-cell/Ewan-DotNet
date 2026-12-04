<?php
// S-008: records Laravel 8's validation message formatting (FormatsMessages + ReplacesAttributes) for every rule
// message in resources/lang/*/validation.php, in ar / en / an unknown locale, with size types, wildcard and implicit
// attributes, inline messages/attributes and data-dependent replacers. It calls the exact path Validator::addFailure
// uses: makeReplacements(getMessage($attribute, $rule), $attribute, $rule, $parameters).
// Usage: php -d xdebug.mode=off tools/compat/validation-parity-probe.php <laravel-root> <out.json>
[$script, $laravel, $out] = $argv;
require $laravel . '/vendor/autoload.php';
$app = require $laravel . '/bootstrap/app.php';
$app->make(Illuminate\Contracts\Console\Kernel::class)->bootstrap();

use Illuminate\Http\UploadedFile;
use Illuminate\Support\Facades\Validator;
use Illuminate\Support\Str;

$params = [
    'accepted_if' => ['type', 'admin'], 'declined_if' => ['type', 'admin'],
    'after' => ['2026-01-01'], 'after_or_equal' => ['start_at'], 'before' => ['end_at'], 'before_or_equal' => ['2026-01-01'],
    'date_equals' => ['tomorrow'], 'date_format' => ['Y-m-d'], 'different' => ['password'], 'digits' => ['4'],
    'digits_between' => ['4', '6'], 'dimensions' => ['min_width=100', 'max_height=50'], 'ends_with' => ['a', 'b'],
    'exists' => ['users', 'id'], 'in' => ['admin', 'client'], 'in_array' => ['items.*.quantity'], 'mimes' => ['jpg', 'png'],
    'mimetypes' => ['image/jpeg', 'image/png'], 'multiple_of' => ['5'], 'not_in' => ['x', 'y'], 'not_regex' => ['/x/'],
    'regex' => ['/x/'], 'required_if' => ['type', 'admin'], 'required_unless' => ['type', 'admin', 'client'],
    'required_with' => ['email', 'phone'], 'required_with_all' => ['email', 'phone'], 'required_without' => ['email'],
    'required_without_all' => ['email', 'phone'], 'same' => ['password_confirmation'], 'starts_with' => ['a'],
    'unique' => ['users', 'phone'], 'prohibited_if' => ['type', 'admin'], 'prohibited_unless' => ['type', 'admin'],
    'prohibits' => ['email', 'phone_code'], 'required_array_keys' => ['a', 'b'],
    'between' => ['1', '10'], 'max' => ['10'], 'min' => ['2'], 'size' => ['5'],
    'gt' => ['amount'], 'gte' => ['amount'], 'lt' => ['missing_field'], 'lte' => ['amount'],
];
$sizeRules = ['between', 'max', 'min', 'size', 'gt', 'gte', 'lt', 'lte'];
$baseData = [
    'phone_code' => 'abc', 'type' => 'admin', 'amount' => '7.50', 'email' => null, 'flag' => true,
    'start_at' => '2026-01-01', 'items' => [['quantity' => 'q', 'unknown_x' => 'u']], 'ar' => ['name' => 'x'],
    'someFieldName' => 'v', 'tags' => ['a', 'b', 'c'],
];

// [attribute, rules-for-attribute (type detection), extra data, inline messages, custom attributes]
$cases = [];
$en = require $laravel . '/resources/lang/en/validation.php';
foreach (array_keys($en) as $key) {
    if (in_array($key, ['custom', 'attributes', 'values'], true)) {
        continue;
    }
    $rule = Str::studly($key);
    $p = $params[$key] ?? [];
    if (in_array($key, $sizeRules, true)) {
        $cases[] = ['phone_code', ['phone_code' => "numeric|$key"], [], [], [], $rule, $p];
        $cases[] = ['phone_code', ['phone_code' => "string|$key"], [], [], [], $rule, $p];
        $cases[] = ['tags', ['tags' => "array|$key"], [], [], [], $rule, $p];
        $cases[] = ['doc', ['doc' => "file|$key"], ['doc' => 'FILE'], [], [], $rule, $p];
        $cases[] = ['phone_code', ['phone_code' => "integer|$key"], ['phone_code' => '12'], [], [], $rule, $p];
    } else {
        $cases[] = ['phone_code', ['phone_code' => $key], [], [], [], $rule, $p];
    }
}

// attribute naming: translated, ' ' (amount), snake of camelCase, direct dotted key, wildcard translated, implicit raw
foreach (['amount', 'someFieldName', 'ar.name', 'en.name', 'items.0.quantity', 'items.0.unknown_x', 'name', 'not_translated_field'] as $attribute) {
    $ruleKey = str_contains($attribute, 'items.') ? preg_replace('/\.0\./', '.*.', $attribute) : $attribute;
    $cases[] = [$attribute, [$ruleKey => 'required'], [], [], [], 'Required', []];
}
// :input, :Attribute / :ATTRIBUTE, values via validation.values, bool and null displayable values
$cases[] = ['phone_code', ['phone_code' => 'in'], [], ['phone_code.in' => ':Attribute (:ATTRIBUTE) got :input'], [], 'In', ['a', 'b']];
$cases[] = ['someFieldName', ['someFieldName' => 'in'], [], ['in' => ':Attribute :ATTRIBUTE :input'], [], 'In', ['a']];
$cases[] = ['flag', ['flag' => 'required_if'], ['flag' => true], [], [], 'RequiredIf', ['flag', '1']];
$cases[] = ['phone_code', ['phone_code' => 'required_if'], [], [], [], 'RequiredIf', ['email', 'x']];
$cases[] = ['phone_code', ['phone_code' => 'required_if'], [], ['required_if' => ':other=:value :input'], [], 'RequiredIf', ['tags', 'x']];
// inline messages: attribute.rule, rule, wildcard attribute key, size rule array form; custom attributes
$cases[] = ['phone_code', ['phone_code' => 'required'], [], ['phone_code.required' => 'custom :attribute'], [], 'Required', []];
$cases[] = ['items.0.quantity', ['items.*.quantity' => 'required'], [], ['items.*.quantity.required' => 'wild :attribute'], [], 'Required', []];
$cases[] = ['phone_code', ['phone_code' => 'string|max'], [], ['max' => ['string' => 'S:max', 'numeric' => 'N:max']], [], 'Max', ['3']];
$cases[] = ['phone_code', ['phone_code' => 'required'], [], [], ['phone_code' => 'My Code'], 'Required', []];
$cases[] = ['items.0.quantity', ['items.*.quantity' => 'required'], [], [], ['items.*.quantity' => 'Qty'], 'Required', []];
$cases[] = ['phone_code', ['phone_code' => 'required_with'], [], [], ['email' => 'Mail'], 'RequiredWith', ['email', 'phone_code']];
// data-dependent replacers: gt with other present (numeric/string/array), before with a date vs a field, unknown rule
$cases[] = ['phone_code', ['phone_code' => 'numeric|gt'], ['phone_code' => '3'], [], [], 'Gt', ['amount']];
$cases[] = ['phone_code', ['phone_code' => 'string|gte'], [], [], [], 'Gte', ['someFieldName']];
$cases[] = ['tags', ['tags' => 'array|lt'], [], [], [], 'Lt', ['tags']];
$cases[] = ['doc', ['doc' => 'file|lte'], ['doc' => 'FILE', 'doc2' => 'FILE'], [], [], 'Lte', ['doc2']];
$cases[] = ['phone_code', ['phone_code' => 'before'], [], [], [], 'Before', ['tomorrow']];
$cases[] = ['phone_code', ['phone_code' => 'after'], [], [], [], 'After', ['start_at']];
$cases[] = ['start_at', ['start_at' => 'date|after_or_equal'], [], [], [], 'AfterOrEqual', ['2026-12-04 15:30:00']];
$cases[] = ['start_at', ['start_at' => 'date|before'], [], [], [], 'Before', ['+1 day']];
$cases[] = ['phone_code', ['phone_code' => 'int|max'], [], [], [], 'Max', ['10']];
$cases[] = ['phone_code', ['phone_code' => 'numeric|gt'], ['phone_code' => 5, 'amount' => 1234567.891], ['gt' => ':input > :value'], [], 'Gt', ['amount']];
$cases[] = ['phone_code', ['phone_code' => 'in'], ['phone_code' => null], ['in' => '[:input]'], [], 'In', ['a']];
$cases[] = ['phone_code', ['phone_code' => 'in'], ['phone_code' => 2.5], ['in' => '[:input] :values'], [], 'In', ['a', '1']];
$cases[] = ['phone_code', ['phone_code' => 'in'], ['phone_code' => false], ['in' => '[:input] :values'], [], 'In', ['a', '1']];
$cases[] = ['phone_code', ['phone_code' => 'no_such_rule'], [], [], [], 'NoSuchRule', []];
$cases[] = ['phone_code', ['phone_code' => 'dimensions'], [], ['dimensions' => ':min_width x :max_height x :ratio'], [], 'Dimensions', ['min_width=100', 'max_height=50']];

$result = ['php' => PHP_VERSION, 'laravel' => app()->version(), 'baseData' => $baseData, 'cases' => []];
foreach (['ar', 'en', 'fr'] as $locale) {
    foreach ($cases as [$attribute, $rules, $extra, $messages, $attributes, $rule, $parameters]) {
        app()->setLocale($locale);
        app('translator')->setLoaded([]); // a request starts with nothing loaded
        $data = array_replace($baseData, $extra);
        $live = $data;
        foreach ($live as $k => $v) {
            if ($v === 'FILE') {
                $live[$k] = UploadedFile::fake()->create("$k.pdf", $k === 'doc' ? 120 : 300);
            }
        }
        $validator = Validator::make($live, $rules, $messages, $attributes);
        try {
            $message = (fn () => $this->makeReplacements($this->getMessage($attribute, $rule), $attribute, $rule, $parameters))->call($validator);
        } catch (Throwable $e) {
            $message = ['exception' => get_class($e), 'text' => $e->getMessage()]; // in production: 500 Server Error
        }
        $files = [];
        foreach ($data as $k => $v) {
            if ($v === 'FILE') {
                $files[$k] = $k === 'doc' ? 120 : 300;
            }
        }
        $result['cases'][] = [
            'locale' => $locale, 'attribute' => $attribute, 'rules' => $rules, 'data' => array_diff_key($extra, $files),
            'filesKb' => (object) $files, 'messages' => (object) $messages, 'attributes' => (object) $attributes,
            'rule' => $rule, 'parameters' => $parameters, 'message' => $message,
        ];
    }
}

$json = json_encode($result, JSON_UNESCAPED_UNICODE | JSON_UNESCAPED_SLASHES | JSON_PRETTY_PRINT);
file_put_contents($out, str_replace("\r\n", "\n", $json) . "\n");
echo 'wrote ' . count($result['cases']) . " cases to $out\n";
