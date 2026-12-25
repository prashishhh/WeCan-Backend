-- The first list of banned words (decision C23), for the owner to review. It holds insults, slurs and offers of sexual
-- services, and is offensive by nature. Staff change the list later through the dashboard, not through migrations.
--
-- Words with an ordinary second meaning or that are also names, such as the Nepali word for a bear, are left out, because
-- a refused bio with nothing wrong in it is worse than a word that people can report.
BEGIN;
SET LOCAL lock_timeout = '5s';

INSERT INTO wecan.banned_words (word, language) VALUES
    ('asshole', 'en'), ('bastard', 'en'), ('bitch', 'en'), ('blowjob', 'en'), ('bullshit', 'en'), ('call girl', 'en'),
    ('call girls', 'en'), ('chink', 'en'), ('cunt', 'en'), ('dickhead', 'en'), ('escort service', 'en'),
    ('faggot', 'en'), ('fuck', 'en'), ('fucker', 'en'), ('fucking', 'en'), ('handjob', 'en'), ('kill yourself', 'en'),
    ('motherfucker', 'en'), ('nigga', 'en'), ('nigger', 'en'), ('nude pics', 'en'), ('nudes', 'en'), ('paki', 'en'),
    ('porn', 'en'), ('retard', 'en'), ('sex chat', 'en'), ('sex service', 'en'), ('shit', 'en'), ('slut', 'en'),
    ('tranny', 'en'), ('whore', 'en'),
    ('चिक्ने', 'ne'), ('मुजी', 'ne'), ('माचिक्ने', 'ne'), ('रन्डी', 'ne'), ('रण्डी', 'ne'), ('वेश्या', 'ne'),
    ('लाडो', 'ne'), ('पुती', 'ne'), ('हरामी', 'ne'), ('यौन सेवा', 'ne'),
    ('chikne', 'ne'), ('machikne', 'ne'), ('muji', 'ne'), ('mujhi', 'ne'), ('harami', 'ne');

COMMIT;
