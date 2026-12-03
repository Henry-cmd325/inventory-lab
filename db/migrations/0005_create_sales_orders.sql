-- 0005: sales orders (run 6). Constraints repeat the SalesOrder rules as defense in depth.
CREATE TABLE sales_orders (
    id         uuid         PRIMARY KEY,
    customer   varchar(100) NOT NULL CHECK (length(btrim(customer)) BETWEEN 1 AND 100),
    status     varchar(10)  NOT NULL CHECK (status IN ('open', 'shipped', 'cancelled')),
    version    integer      NOT NULL CHECK (version >= 1),
    created_at timestamptz  NOT NULL DEFAULT now()
);

CREATE TABLE sales_order_lines (
    order_id uuid        NOT NULL REFERENCES sales_orders (id),
    line_no  smallint    NOT NULL CHECK (line_no BETWEEN 1 AND 50),           -- 1 to 50 lines
    sku      varchar(32) NOT NULL REFERENCES stock_items (sku),             -- only stored SKUs can be reserved
    quantity integer     NOT NULL CHECK (quantity BETWEEN 1 AND 1000000),
    PRIMARY KEY (order_id, line_no),
    UNIQUE (order_id, sku)                                                  -- a SKU on at most one line
);

-- The list slice filters by customer (and status) and pages by creation order.
CREATE INDEX sales_orders_by_customer ON sales_orders (customer, created_at, id);
CREATE INDEX sales_orders_by_created ON sales_orders (created_at, id);
