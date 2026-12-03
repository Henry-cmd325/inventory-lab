-- 0004: stock adjustments (run 5). Constraints repeat the StockAdjustment rules as defense in depth.
CREATE TABLE stock_adjustments (
    id         uuid         PRIMARY KEY,
    sku        varchar(32)  NOT NULL REFERENCES stock_items (sku),
    reason     varchar(10)  NOT NULL CHECK (reason IN ('damaged', 'expired', 'lost', 'found')),
    quantity   integer      NOT NULL CHECK (quantity BETWEEN 1 AND 1000000),
    note       varchar(200) CHECK (note IS NULL OR (note <> '' AND note = btrim(note))),
    status     varchar(10)  NOT NULL CHECK (status IN ('applied', 'reversed')),
    version    integer      NOT NULL CHECK (version >= 1),
    created_at timestamptz  NOT NULL DEFAULT now()
);

-- The list slice filters by SKU (and reason, status) and pages by creation order.
CREATE INDEX stock_adjustments_by_sku ON stock_adjustments (sku, created_at, id);
CREATE INDEX stock_adjustments_by_created ON stock_adjustments (created_at, id);
