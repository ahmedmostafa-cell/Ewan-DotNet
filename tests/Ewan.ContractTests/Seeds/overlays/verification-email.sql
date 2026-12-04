-- Setting branch: account verification by e-mail instead of phone.
UPDATE settings SET value = 'email' WHERE `key` = 'verification_type';
