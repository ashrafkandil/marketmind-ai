import {
  createColumnHelper,
  flexRender,
  getCoreRowModel,
  useReactTable,
} from '@tanstack/react-table';
import type { Anomaly } from '../api/schemas';

const columnHelper = createColumnHelper<Anomaly>();

const columns = [
  columnHelper.accessor('date', {
    header: 'Date (UTC)',
  }),
  columnHelper.accessor('score', {
    header: 'Modified z-score',
    cell: (info) => info.getValue().toFixed(2),
  }),
  columnHelper.accessor('threshold', {
    header: 'Threshold',
    cell: (info) => info.getValue().toFixed(2),
  }),
  columnHelper.accessor('method', {
    header: 'Method',
  }),
  columnHelper.accessor('explanation', {
    header: 'Explanation',
  }),
];

interface AnomaliesTableProps {
  anomalies: Anomaly[];
}

export function AnomaliesTable({ anomalies }: AnomaliesTableProps): React.JSX.Element {
  const table = useReactTable({
    data: anomalies,
    columns,
    getCoreRowModel: getCoreRowModel(),
  });

  if (anomalies.length === 0) {
    return <p className="muted">No anomalies were flagged for this series.</p>;
  }

  return (
    <div className="table-wrap">
      <table data-testid="anomalies-table">
        <thead>
          {table.getHeaderGroups().map((headerGroup) => (
            <tr key={headerGroup.id}>
              {headerGroup.headers.map((header) => (
                <th key={header.id}>
                  {flexRender(header.column.columnDef.header, header.getContext())}
                </th>
              ))}
            </tr>
          ))}
        </thead>
        <tbody>
          {table.getRowModel().rows.map((row) => (
            <tr key={row.id}>
              {row.getVisibleCells().map((cell) => (
                <td key={cell.id}>
                  {flexRender(cell.column.columnDef.cell, cell.getContext())}
                </td>
              ))}
            </tr>
          ))}
        </tbody>
      </table>
    </div>
  );
}
