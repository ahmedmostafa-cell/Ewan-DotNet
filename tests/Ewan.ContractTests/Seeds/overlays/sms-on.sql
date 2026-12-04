-- Setting branch: SMS service enabled (OTP sent through OurSMS instead of the fixed 1111).
UPDATE settings SET value = 'enable' WHERE `key` = 'use_sms_service';
