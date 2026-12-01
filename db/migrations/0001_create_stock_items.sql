-- 0001: stock items (runs 1 and 2). Was db/init.sql; IF NOT EXISTS keeps it safe on databases that init.sql created.
-- Schema for inventory-lab. The domain classes are the source of truth;
-- constraints here repeat critical rules as defense in depth.
CREATE TABLE IF NOT EXISTS stock_items (
    sku      varchar(32) PRIMARY KEY CHECK (sku ~ '^[A-Z0-9-]{1,32}$'),
    on_hand  integer     NOT NULL CHECK (on_hand >= 0),  -- stock on hand can never go negative
    reserved integer     NOT NULL DEFAULT 0 CHECK (reserved >= 0),
    version  integer     NOT NULL CHECK (version >= 1),
    CHECK (reserved <= on_hand)                            -- reserved stock is never more than on hand
);
