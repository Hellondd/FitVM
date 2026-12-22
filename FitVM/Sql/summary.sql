-- Отдельные группы для продаж и проходов. JOIN размножил бы стоимость карты.
SELECT 'sales' AS metric, to_char(starts, 'YYYY-MM') AS period, sum(price) AS amount
FROM cards
GROUP BY to_char(starts, 'YYYY-MM')
UNION ALL
SELECT 'traffic', extract(isodow FROM entered)::text, count(*)::numeric
FROM visits WHERE attended
GROUP BY extract(isodow FROM entered)
ORDER BY metric, period;
