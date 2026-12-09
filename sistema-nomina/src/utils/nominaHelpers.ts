import { NominaDetalleHistorico, NominaItem } from '../types/nomina';

export const isUnregisteredEmployee = (item: NominaItem): boolean =>
  !item.empleadoExiste ||
  item.eStatusEmpleado === 'NO_EXISTE' ||
  Boolean(item.nombreEmpleado?.includes('NO REGISTRADO'));

export const getSueldoYDevengado = (det: NominaDetalleHistorico) => {
  let sueldo = det.sueldoPeriodo || 0;
  let devengado = det.totalDevengado || 0;
  const extras = (det.incentivo || 0) + (det.reembolso || 0) + (det.horasExtras || 0);

  if (sueldo <= 0 && devengado > 0) {
    sueldo = Math.max(0, devengado - extras);
  } else if (devengado <= 0 && sueldo > 0) {
    devengado = sueldo + extras;
  }
  return { sueldo, devengado };
};

export const mapDetalleToNominaItem = (det: NominaDetalleHistorico, quincena = '1Q'): NominaItem => {
  const { sueldo, devengado } = getSueldoYDevengado(det);
  return {
    codigoEmpleado: det.codigoEmpleado,
    nombreEmpleado: det.nombreEmpleadoSnapshot,
    sueldoBase: sueldo,
    quincena,
    incentivo: det.incentivo || 0,
    reembolso: det.reembolso || 0,
    horasExtras: det.horasExtras || 0,
    prestamo: det.prestamo || 0,
    cuotaCumpleanos: det.cuotaCumpleanos || 0,
    seguroVehiculo: det.seguroVehiculo || 0,
    seguroMedico: det.seguroMedico || 0,
    sfs: det.sfs || 0,
    afp: det.afp || 0,
    isr: det.isr || 0,
    totalDevengado: devengado,
    totalDeducciones: det.totalDeducciones || 0,
    netoAPagar: det.netoPagado || 0,
    emailDestinatario: det.emailDestinatario,
    empleadoExiste: true,
  };
};
