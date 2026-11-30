INSERT INTO employees (id, name, office, department, device_id) VALUES
    ('E-1001', 'Priya Sharma', 'Chennai',   'Sales',       'LT-2291'),
    ('E-1002', 'Rahul Mehta',  'Pune',      'Finance',     'LT-3307'),
    ('E-1003', 'Rahul Verma',  'Bengaluru', 'Engineering', 'LT-1180'),
    ('E-1004', 'Anita Rao',    'Chennai',   'Marketing',   'LT-2040');

INSERT INTO devices (id, model, operating_system, office_build, office_build_days_behind, days_since_last_patch, health) VALUES
    ('LT-2291', 'Dell Latitude 7440',        'Windows 11 23H2', 'Microsoft 365 Apps 2402', 60, 60, 'Office build is 60 days behind; last patched 60 days ago'),
    ('LT-3307', 'Lenovo ThinkPad T14',       'Windows 11 24H2', 'Microsoft 365 Apps 2410',  0,  5, 'Up to date'),
    ('LT-1180', 'Lenovo ThinkPad X1 Carbon', 'Windows 11 24H2', 'Microsoft 365 Apps 2410',  0,  3, 'Up to date'),
    ('LT-2040', 'Dell Latitude 5540',        'Windows 11 24H2', 'Microsoft 365 Apps 2410',  0,  7, 'Up to date');

INSERT INTO services (name) VALUES ('Outlook'), ('VPN'), ('Teams');

INSERT INTO incidents (id, service, office, summary, estimated_resolution, status) VALUES
    ('INC-4471', 'VPN', 'Pune', 'VPN gateway outage affecting all Pune office users', 'within 30 minutes', 'active');

INSERT INTO kb_articles (id, title, keywords, steps) VALUES
    ('KB-112', 'Outlook crashes on start',
     'outlook crash crashes crashing freeze start email',
     'Run Office Quick Repair from Settings > Apps
Start Outlook in safe mode (outlook.exe /safe)
Disable COM add-ins, then restart Outlook
Install pending Office updates'),
    ('KB-205', 'VPN connection fails',
     'vpn connect connection remote tunnel',
     'Disconnect and reconnect the VPN client
Sign out and re-authenticate with MFA
Restart the VPN client service'),
    ('KB-310', 'Teams audio not working',
     'teams audio microphone speaker call',
     'Select the correct device in Teams settings
Clear the Teams cache
Update audio drivers');

INSERT INTO tickets (number, employee_id, summary, priority, status, kb_article_id) VALUES
    (1031, 'E-1004', 'Printer on 3rd floor not printing', 'P3', 'Open', NULL);

UPDATE sqlite_sequence SET seq = 1042 WHERE name = 'tickets';
