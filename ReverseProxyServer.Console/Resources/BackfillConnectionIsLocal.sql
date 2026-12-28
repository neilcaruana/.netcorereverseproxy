-- Run once on each existing database without Connections.IsLocal, before upgrading.
-- Use a single execution with stop-on-error enabled and take a backup first.
SAVEPOINT backfill_connection_is_local;

ALTER TABLE Connections ADD COLUMN IsLocal INTEGER NOT NULL DEFAULT 0
	CHECK (IsLocal IN (0, 1));

-- RemoteAddress is written using .NET IPAddress.ToString(). Match the
-- canonical forms of the non-public ranges in NetworkHelper.IsPublicIpAddress.
WITH addresses AS (
	SELECT Id, lower(RemoteAddress) AS address FROM Connections
), normalized AS (
	SELECT Id, address,
		   CASE WHEN address GLOB '::ffff:*.*' THEN substr(address, 8)
				ELSE address END AS ipv4
	FROM addresses
)
UPDATE Connections SET IsLocal = 1
WHERE Id IN (
	SELECT Id FROM normalized
	WHERE ipv4 GLOB '10.*'
	   OR ipv4 GLOB '127.*'
	   OR ipv4 GLOB '169.254.*'
	   OR ipv4 GLOB '172.1[6-9].*'
	   OR ipv4 GLOB '172.2[0-9].*'
	   OR ipv4 GLOB '172.3[01].*'
	   OR ipv4 GLOB '192.168.*'
	   OR address = '::1' OR address GLOB '::1%[0-9]*'
	   OR address GLOB 'f[cd][0-9a-f][0-9a-f]:*'
	   OR address GLOB 'fe[89ab][0-9a-f]:*'
);

CREATE INDEX IF NOT EXISTS IX_Connections_NonLocal_Time_RemoteAddress
ON Connections (ConnectionTime DESC, RemoteAddress) WHERE IsLocal = 0;

RELEASE SAVEPOINT backfill_connection_is_local;