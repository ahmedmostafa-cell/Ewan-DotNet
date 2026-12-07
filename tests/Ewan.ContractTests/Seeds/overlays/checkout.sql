-- Setting branch (S-043): stores with an empty wallet can take orders (min_provider_wallet below 0); the rest of the
-- checkout settings are the baseline's (distance shipping at 20/km, 15% VAT, 15% app percentage).
UPDATE settings SET value = '-1' WHERE `key` = 'min_provider_wallet';
