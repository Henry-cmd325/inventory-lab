-- 0003: cycle counts (run 4). Constraints repeat the StockCount and StockItem rules as defense in depth.
-- Existing rows are not being counted, so the new column defaults to false.
ALTER TABLE stock_items ADD COLUMN being_counted boolean NOT NULL DEFAULT false;

CREATE TABLE stock_counts (
    id         uuid        PRIMARY KEY,
    sku        varchar(32) NOT NULL REFERENCES stock_items (sku),
    status     varchar(10) NOT NULL CHECK (status IN ('open', 'posted', 'cancelled')),
    expected   integer     NOT NULL CHECK (expected >= 0),
    counted    integer     CHECK (counted >= 0),
    version    integer     NOT NULL CHECK (version >= 1),
    created_at timestamptz NOT NULL DEFAULT now(),
    CHECK (status <> 'posted' OR counted IS NOT NULL)          -- a posted count has a counted quantity
);

-- Only one count of a SKU runs at a time.
CREATE UNIQUE INDEX stock_counts_one_open_per_sku ON stock_counts (sku) WHERE status = 'open';

-- The list slice filters by status and pages by creation order.
CREATE INDEX stock_counts_by_status ON stock_counts (status, created_at, id);
